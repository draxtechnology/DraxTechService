#region usings
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Ports;
using System.Linq;
using System.Text;
using System.Threading;
using DraxTechnology.Data;
#endregion

namespace DraxTechnology.Panels
{
    internal abstract class AbstractPanel
    {
        #region Constants
        protected const byte kHeartbeatInitialDelaySeconds = 60;
        protected const byte kHeartbeatDelaySeconds = 60;
        protected const string ksettingsetupsection = "SETUP";
        protected const string ksettingsyncrosection = "SYNCRO";
        protected const string ksettingsignifiresection = "SIGNIFIRE";
        protected const string ksettingpanelsection = "PANEL";
        protected const string ksettingmainsection = "MAIN";
        private const string kinifolder = "";
        #endregion

        #region Fields
        protected readonly List<byte> buffer = new List<byte>();
        // Serialises serial-read + Parse. SerialPort raises DataReceived on
        // thread-pool threads that can overlap while a handler is still
        // running (the base handler holds its event open a full second), and
        // two overlapped handlers then race AddRange/Clear/RemoveRange on the
        // shared parse buffer — corrupting frame order or throwing mid-scan.
        // Take this around the read+Parse block in every DataReceived
        // handler; fake_timer's Parse call comes through Parse directly and
        // panels needing it there can lock in Parse instead.
        protected readonly object parseLock = new object();
        protected Timer heartbeat_timer;
        public readonly string Extension;
        public DateTime lastDataReceived = DateTime.MinValue;

        private Queue<byte[]> commandQueue = new Queue<byte[]>();
        private object queueLock = new object();

        // ---- Response-gated analogue request queue --------------------------
        // A panel answers one Extended Device Status request at a time, and a
        // networked panel has to fetch the data over the inter-panel link. The
        // client's scan loop fires blind (~2.5 req/s observed), which drove a
        // two-panel Inspire network into a "Software Failure" comms fault
        // (event 302, real-panel test 2026-07-30). Same philosophy as the AMX
        // writer's MAK gate: hold each request until the previous response
        // arrives (NoteAnalogueResponse from Parse) or the timeout passes.
        private readonly Queue<string> analogueRequestQueue = new Queue<string>();
        private readonly object analogueGateLock = new object();
        private bool analogueRequestInFlight = false;
        private DateTime analogueRequestSentAt = DateTime.MinValue;
        private Timer analoguePumpTimer;
        protected virtual int AnalogueResponseTimeoutMs => 3000;

        // Shared analogue readings store (data\analogue.db under the configured
        // base). Panels that support analogue readback call InitAnalogueStore()
        // once at construction; a store failure downgrades to running without
        // the database rather than failing the service.
        protected AnalogueEventsContext _analogueDb;

        // Shared counters behind the client's "Heart Beats: N - Messages: N"
        // display (GetPanelHandShake / GetPanelNumMessages). Panels count via
        // CountHeartbeat/CountMessage; Gent and Taktis keep their own overrides.
        private int numHeartbeats = 0;
        private int numMessages = 0;
        #endregion

        #region Properties
        protected SerialPort serialport { get; set; }
        public event EventHandler Fire;
        public event EventHandler OutsideEvents;

        public string Identifier { get; private set; }
        public string GetFileName { get; private set; }
        public string FullFilePath { get; private set; }
        // The configured base folder (default c:\AMX1) — panels build their
        // file paths from this rather than hardcoding the drive.
        protected string BaseFolder { get; private set; }
        public int Offset { get; set; }

        // Abstract properties

        public abstract string FakeString { get; }
        public abstract string PanelVersion { get; }
        public virtual int NumHeartbeats => numHeartbeats;
        public virtual int NumMessages => numMessages;

        protected void CountHeartbeat()
        {
            numHeartbeats++;
            if (numHeartbeats > 1000000) numHeartbeats = 0;
        }

        protected void CountMessage()
        {
            numMessages++;
            if (numMessages > 1000000) numMessages = 0;
        }
        #endregion

        #region Constructors
        public AbstractPanel(string basesettingsfolder, string identifier, string inifile, string extension)
        {
            Identifier = identifier;
            BaseFolder = basesettingsfolder;
            // Inis live in the AMX root (C:\AMX1), where AMX and the legacy
            // network managers keep them, not in this instance's NWM{n} folder.
            // Reading a per-instance copy let it drift from the root file that
            // site engineers edit (Mike, 2026-10-27).
            string inifolder = Path.Combine(AmxFolders.Root(basesettingsfolder), kinifolder);
            if (!Directory.Exists(inifolder))
            {
                Directory.CreateDirectory(inifolder);
            }

            this.Extension = extension;
            this.GetFileName = inifile;
            this.FullFilePath = Path.Combine(inifolder, inifile);
        }
        #endregion

        #region Public Methods
        public abstract void StartUp(int fakemode);
        public abstract void Evacuate(string passedValues);
        public abstract void EvacuateNetwork(string passedValues);
        public abstract void Alert(string passedValues);
        public abstract void Silence(string passedValues);
        public abstract void MuteBuzzers(string passedValues);
        public abstract void Reset(string passedValues);
        public abstract void DisableDevice(string passedValues);
        public abstract void EnableDevice(string passedValues);
        public abstract void DisableZone(string passedValues);
        public abstract void EnableZone(string passedValues);
        public abstract void Analogue(string passedValues);

        public void NotifyClient(string message, bool notifyui = false)
        {
            OutsideEvents?.Invoke(this, new CustomEventArgs(message, notifyui));
        }

        protected void InitAnalogueStore()
        {
            string dbPath = Path.Combine(BaseFolder, "data", "analogue.db");
            try
            {
                // EnsureReady creates the database but not its folder.
                Directory.CreateDirectory(Path.GetDirectoryName(dbPath));
                _analogueDb = new AnalogueEventsContext(dbPath);
                _analogueDb.EnsureReady();
            }
            catch (Exception ex)
            {
                _analogueDb = null;
                EventLogger.WriteToEventLog("Analogue DB unavailable at " + dbPath + ": " + ex.Message, EventLogEntryType.Warning);
            }
        }

        protected void addtoanalogue(string panel, int deviceNode, int deviceLoop, string address, int value)
        {
            if (_analogueDb == null) return;

            try
            {
                _analogueDb.AnalogueEvents.Add(new AnalogueEvent
                {
                    Panel = panel,
                    Node = deviceNode,
                    Loop = deviceLoop,
                    Address = address,
                    Value = value
                });
                _analogueDb.SaveChanges();
                // The context lives for the panel's lifetime and a saved
                // entity stays tracked (state Unchanged) forever — one tracked
                // row per reading grows without bound on scan-heavy sites.
                _analogueDb.ChangeTracker.Clear();
            }
            catch (Exception ex)
            {
                // A store failure must not throw back into the serial receive
                // thread; drop the failed entity so it isn't retried next write.
                _analogueDb.ChangeTracker.Clear();
                NotifyClient("Analogue DB write failed: " + ex.Message, false);
            }
        }

        public void SendEvent(string panel, NwmData type, int inputtype, string text, bool on, int node = 0, int loop = 0, int device = 0)
        {
            EventHandler handler = Fire;

            if (handler != null) handler(this, new CustomEventArgs(text, true));

            if (type == NwmData.AlarmToAmx || type == NwmData.ResetToNwm || type == NwmData.IsolationToAmx)
            {
                amxalarm(text, inputtype, on, node, loop, device);
            }
            else
            {
                amxsend(type, text, inputtype, on, node, loop, device);
            }
        }
        // Virtual so TCP drivers can stop their readers/pumps/sockets too.
        // SERVICERESTART re-enters init_service and rebuilds the panel list;
        // before this was virtual, the old Taktis/Galaxy instances kept their
        // reader loops, heartbeat timers and TCP sessions alive and carried on
        // posting events to AMX through CSAMXSingleton — every event doubled
        // per restart, and the Galaxy Ethernet module's single-client port
        // could stay owned by the orphan.
        public virtual void Shutdown()
        {
            try { _hdTimer?.Dispose(); } catch { }
            _hdTimer = null;

            // Every panel creates its heartbeat timer in its constructor;
            // dispose centrally so no driver leaks a ticking timer.
            try { heartbeat_timer?.Dispose(); } catch { }
            heartbeat_timer = null;

            if (serialport != null)
            {
                try
                {
                    serialport.Close();
                }
                catch
                { }
                serialport.Dispose();
                serialport = null;
            }
        }

        public virtual void Parse(byte[] buffer)
        {
            this.buffer.AddRange(buffer);
            NoteCommsRestored();
        }

        #region Comms monitoring (VB CommsMonitor, default on)
        // The VB polled the panel every 20s and raised "Panel Communications
        // Failure" to AMX after giPollTimeOut unanswered heartbeats
        // (NOTNetManager.bas SendComError: panel 1 + offset, loop 0, address 0,
        // input type 0), clearing it when data resumed. Panels opt in by
        // calling CheckCommsMonitor() from their heartbeat callback; the
        // restore fires from Parse on any received data.
        private bool commsFailed = false;
        // Arms the monitor on its first tick so a panel that has NEVER
        // answered still raises the fault — an AMX started against a dead
        // link showed nothing (Mike/James, 2026-08-06); the VB alarmed
        // within ~80s of boot regardless.
        private DateTime monitorStarted = DateTime.MinValue;
        // 3, not 2: the VB's giPollTimeOut was loosened from 2 to 3 in 2013
        // ("J.M 10/04/13 ... for Bournemouth because of drop outs on busy
        // periods", frmPRLNetworkManager.frm) — 2 false-alarmed on busy links.
        protected virtual int CommsFailAfterMissedHeartbeats => 3;
        // Heartbeat cadence for the comms check and the panel timers. The VB
        // Notifier polled every 20s (tmrHeartbeat 20000ms) — the ID3K family
        // overrides to match; other panels keep the shared 60s default.
        protected virtual int HeartbeatIntervalSeconds => kHeartbeatDelaySeconds;
        // The AMX node the comms failure reports against. The VB convention is
        // panel 1 + offset; a driver instance that represents a specific panel
        // (a standalone Taktis connection with an assigned panel number)
        // overrides so each connection faults on its own number.
        protected virtual int CommsFaultNode => 1 + this.Offset;

        protected void CheckCommsMonitor()
        {
            // Never-received counts from the first monitor tick, not forever:
            // silence is measured from the last data or, before any data has
            // arrived, from when monitoring began — so a dead-from-boot link
            // faults on the same three-heartbeat timing as a mid-run break.
            if (monitorStarted == DateTime.MinValue)
                monitorStarted = DateTime.Now;
            DateTime baseline = lastDataReceived == DateTime.MinValue
                ? monitorStarted
                : lastDataReceived;
            double silentSeconds = (DateTime.Now - baseline).TotalSeconds;
            if (!commsFailed && silentSeconds > HeartbeatIntervalSeconds * CommsFailAfterMissedHeartbeats)
            {
                commsFailed = true;
                this.NotifyClient($"No panel data for {(int)silentSeconds}s — Panel Communications Failure sent to AMX");
                SendCommsFail(true);
            }
        }

        protected void NoteCommsRestored()
        {
            if (commsFailed)
            {
                commsFailed = false;
                this.NotifyClient("Panel data resumed — Panel Communications Failure cleared on AMX");
                SendCommsFail(false);
            }
        }

        private void SendCommsFail(bool on)
        {
            try
            {
                int evnum = CSAMXSingleton.CS.MakeInputNumber(CommsFaultNode, 0, 0, 0, on);
                if (on)
                    CSAMXSingleton.CS.SendAlarmToAMX(evnum, "Panel Communications Failure", "", "");
                else
                    CSAMXSingleton.CS.SendResetToAMX(evnum, "Panel Communications Failure", "", "");
                CSAMXSingleton.CS.FlushMessages();
            }
            catch (Exception ex)
            {
                this.NotifyClient("Comms-fail send to AMX failed: " + ex.Message, false);
            }
        }
        #endregion

        #region Persisted isolation state
        // The extra AMX isolation event is gated on per-point transitions
        // (HandlePostSwitchDispatch / the Inspire Isolate block), so the set
        // of points AMX currently shows isolated has to survive a service
        // restart: an enable that finds an empty set swallows the clear and
        // the AMX isolation row sticks (seen on the real Inspire,
        // 2026-08-04), while a panel re-list after a restart double-raises.
        // One "p2,p3,p4,p1" line per point, alongside analogue.db under the
        // configured base folder. The input type p1 is part of the key — see
        // the _activeIsolations comments in the ID3K drivers.
        private string IsolationStateFile =>
            Path.Combine(BaseFolder, "data", "isolations-" + GetFileName + ".txt");

        protected void LoadIsolationState(HashSet<(int p2, int p3, int p4, int p1)> set)
        {
            try
            {
                if (!File.Exists(IsolationStateFile)) return;
                foreach (string line in File.ReadAllLines(IsolationStateFile))
                {
                    string[] parts = line.Split(',');
                    if (parts.Length < 3 ||
                        !int.TryParse(parts[0], out int p2) ||
                        !int.TryParse(parts[1], out int p3) ||
                        !int.TryParse(parts[2], out int p4))
                    {
                        continue;
                    }
                    // Three-field lines predate the p1 key; those points could
                    // only have been plain-device isolations (Isolate = 4).
                    // Keep that default on a corrupt fourth field too — a bare
                    // TryParse zeroed p1 on failure, loading the point keyed
                    // as input type 0 (Fire) so its real enable never matched.
                    int p1 = (int)enmPRLAlarmType.Isolate;
                    if (parts.Length >= 4 && int.TryParse(parts[3], out int parsedP1))
                        p1 = parsedP1;
                    set.Add((p2, p3, p4, p1));
                }
                if (set.Count > 0)
                    this.NotifyClient($"Restored {set.Count} active isolation(s) from the last run", false);
            }
            catch (Exception ex)
            {
                // Never let state restore take the service down — worst case
                // is the pre-persistence behaviour (an empty set).
                this.NotifyClient("Isolation state load failed (starting empty): " + ex.Message, false);
            }
        }

        protected void SaveIsolationState(HashSet<(int p2, int p3, int p4, int p1)> set)
        {
            try
            {
                Directory.CreateDirectory(Path.Combine(BaseFolder, "data"));
                string[] lines = new string[set.Count];
                int i = 0;
                foreach (var p in set)
                    lines[i++] = p.p2 + "," + p.p3 + "," + p.p4 + "," + p.p1;
                File.WriteAllLines(IsolationStateFile, lines);
            }
            catch (Exception ex)
            {
                this.NotifyClient("Isolation state save failed: " + ex.Message, false);
            }
        }
        #endregion

        #region Disabled-zone tracking
        // Zone disablements book their AMX row here so the matching zone
        // enable can send the reset that clears it — the panel sends no
        // per-row clear, only the zone-enable event (real Inspire, whole-day
        // trace 2026-08-07). The event number is captured at book time so the
        // reset always matches the row as it was sent, even if an address
        // offset setting changes in between. In-memory only: a service
        // restart loses the bookings — the same open reconciliation question
        // as a panel re-list mid comms drop.
        protected sealed class DisabledZoneTracker
        {
            private readonly object gate = new object();
            private readonly List<(int zone, int evnum)> entries = new List<(int zone, int evnum)>();

            public void Book(int zone, int evnum)
            {
                lock (gate) entries.Add((zone, evnum));
            }

            // Removes and returns the booked event numbers for a zone. The
            // caller owns sending the resets — the reset text belongs to the
            // enable event being handled.
            public List<int> Sweep(int zone)
            {
                lock (gate)
                {
                    List<int> swept = entries.Where(e => e.zone == zone).Select(e => e.evnum).ToList();
                    entries.RemoveAll(e => e.zone == zone);
                    return swept;
                }
            }
        }

        // One per panel — each driver family that reports zone disablement
        // wires its disable/enable pair through this (the ID3K family in
        // AbstractPanelId3k.HandlePostSwitchDispatch, Inspire in its own
        // dispatch; remaining drivers as their wire semantics are confirmed).
        protected readonly DisabledZoneTracker disabledZones = new DisabledZoneTracker();
        #endregion

        #region Sent-alarm tracking
        // Panels that never send an "off" for a fire (the Inspire, Janssen logs
        // 2026-10-27: 211 fires, none cleared) rely on the panel reset to clear
        // AMX. The legacy VB kept every alarm it sent in garyAlarmsSent and, on
        // SystemReset, sent an off for each one and emptied the list
        // (NOTNetManager.bas:2847-2910, 3081-3105). Event numbers are stored in
        // their off form (MakeInputNumber on=false) ready for SendResetToAMX.
        // In-memory only, like the zone bookings: a service restart forgets.
        protected sealed class SentAlarmTracker
        {
            private readonly object gate = new object();
            private readonly List<int> entries = new List<int>();

            public void Track(int offEvnum)
            {
                lock (gate)
                {
                    if (!entries.Contains(offEvnum)) entries.Add(offEvnum);
                }
            }

            // The panel cleared this one itself, so the reset needn't.
            public void Forget(int offEvnum)
            {
                lock (gate) entries.Remove(offEvnum);
            }

            // Removes and returns everything tracked. The caller sends the offs.
            public List<int> SweepAll()
            {
                lock (gate)
                {
                    List<int> swept = new List<int>(entries);
                    entries.Clear();
                    return swept;
                }
            }
        }

        protected readonly SentAlarmTracker sentAlarms = new SentAlarmTracker();
        #endregion

        public virtual void SerialPort_Datareceived(object sender, SerialDataReceivedEventArgs e)
        {
            // Stamp every received-bytes event so GETCOMMPORTSTATUS can report
            // "Data Last Received: <ts>" — drives the client's connection
            // progress bar. Overrides that don't call base must do this too
            // (PanelGent does at line 1096; PanelEspa and PanelMorleyZX need
            // the same stamp at the top of their handlers).
            lastDataReceived = DateTime.Now;

            // Bus is busy — bytes are arriving. Hold any half-duplex transmit until the
            // frame has fully landed (Parse signals completion via NoteHalfDuplexReceive).
            // Stamped here, before the Sleep below, so a command queued during the read
            // window correctly sees the bus as active rather than racing into a collision.
            NoteHalfDuplexReceive(false);

            // TODO(2026-05-23): this 1-second Sleep is a fixed wait giving the
            // SerialPort buffer time to accumulate the rest of a frame before
            // we read it. It's an anti-pattern (serialises receive at 1 Hz on
            // chatty panels) and should be replaced with a bounded poll-until-
            // buffer-stable loop like PanelGent already uses at line ~1183.
            // Leaving as-is for now because every panel that doesn't override
            // depends on it for frame accumulation — needs per-panel testing
            // (Notifier, MorleyZX, MorleyMax, Pearl, RSM) before swapping in
            // the bounded version.
            System.Threading.Thread.Sleep(1000);
            // The sleep stays OUTSIDE the lock: overlapped handlers sleep in
            // parallel, then serialise on the read — the second finds zero
            // bytes and returns.
            lock (parseLock)
            {
                int bytestoread;
                byte[] readbytes;
                int numberread;
                try
                {
                    bytestoread = serialport.BytesToRead;
                    if (bytestoread == 0) return;
                    readbytes = new byte[bytestoread];
                    numberread = serialport.Read(readbytes, 0, bytestoread);
                }
                catch (Exception ex)
                {
                    // A removed USB adaptor kills the handle mid-event (VB error
                    // 8021) — an unhandled throw here is on the SerialPort event
                    // thread and would take the service down. Close so the next
                    // send attempts a fresh Open once the port re-enumerates; the
                    // comms monitor raises the AMX failure in the meantime.
                    this.NotifyClient("Serial read failed (adaptor removed?): " + ex.Message, false);
                    try { serialport.Close(); } catch { }
                    return;
                }
                if (numberread == 0) return;

                // Parse runs on the SerialPort.DataReceived thread and decodes raw panel
                // bytes (Convert.ToInt32/ToDecimal on field slices, fixed-offset indexing).
                // A corrupt or partial frame can throw here; an unhandled throw on the
                // event thread loses the frame and can leave the parser's buffer desynced.
                // Guard centrally so a single bad frame can never take the read path down —
                // log it and let the next DataReceived event re-drive parsing.
                try
                {
                    Parse(readbytes);
                }
                catch (Exception ex)
                {
                    this.NotifyClient($"Parse error ({this.GetType().Name}): {ex.Message}");
                }
            }
        }

        public Boolean SerialPortIsOpen()
        {
            if (serialport == null) return false;
            return serialport.IsOpen;
        }

        // Whether the panel link is up, for the client's GETCOMMPORTSTATUS
        // dot. Serial panels answer from the port; the TCP drivers (Taktis,
        // Galaxy) override with their socket state.
        public virtual bool LinkIsOpen()
        {
            return SerialPortIsOpen();
        }

        public T GetSetting<T>(string section, string name)
        {
            return SettingsSingleton.Instance(this.FullFilePath).GetSetting<T>(section, name);
        }

        // Called after the client's Setup Save (SETTINGSSAVE). A panel that holds a
        // setting in a field (read once at start-up) picks up the new value here;
        // settings read on each use need nothing.
        public virtual void SettingsSaved() { }

        #endregion

        #region Protected Methods
        protected virtual void heartbeat_timer_callback(object sender)
        {
            Console.WriteLine(DateTime.Now + ": " + "Sent Heartbeat");
            CountHeartbeat();
        }
        protected bool serialsend(byte[] toSend)
        {
            // Always add to queue first
            QueueCommand(toSend);
            this.NotifyClient("Command added to queue");

            // If port is open, process the queue immediately
            if (serialport?.IsOpen == true)
            {
                this.ProcessQueuedCommands();
                return true;
            }
            else
            {
                this.NotifyClient("Port not open, command queued for later");
                return false;
            }
        }

        private void QueueCommand(byte[] command)
        {
            lock (queueLock)
            {
                commandQueue.Enqueue(command);
                this.NotifyClient($"Command queued (queue size: {commandQueue.Count})", false);
            }
        }

        protected void ProcessQueuedCommands()
        {
            lock (queueLock)
            {
                if (commandQueue.Count == 0)
                {
                    Console.WriteLine(DateTime.Now + ": " + "No queued commands to process");
                    return;
                }

                this.NotifyClient($"Processing {commandQueue.Count} queued commands", false);

                int successCount = 0;
                int failCount = 0;

                while (commandQueue.Count > 0)
                {
                    byte[] command = commandQueue.Peek(); // Look at first item without removing

                    if (serialport?.IsOpen == true)
                    {
                        try
                        {
                            serialport.Write(command, 0, command.Length);
                            string hex = BitConverter.ToString(command);
                            // File log, not console — the sent bytes are the evidence
                            // needed when a panel ignores a command (2026-07-16).
                            this.NotifyClient($"Queued command sent (Hex): {hex}", false);

                            commandQueue.Dequeue(); // Remove from queue after successful send
                            successCount++;

                            // Small delay between queued commands to avoid overwhelming the device
                            Thread.Sleep(50);
                        }
                        catch (Exception ex)
                        {
                            this.NotifyClient($"Failed to send queued command: {ex.Message}", false);
                            failCount++;
                            break; // Stop processing if send fails
                        }
                    }
                    else
                    {
                        Console.WriteLine(DateTime.Now + ": " + "Port closed while processing queue");
                        break; // Port closed, stop processing
                    }
                }

                this.NotifyClient($"Sent {successCount} queued commands ({commandQueue.Count} remaining)", false);
            }
        }

        protected bool serialsendstring(string[] values)
        {
            if (serialport?.IsOpen == true)
            {
                byte[] toSend = values
                    .Where(v => !string.IsNullOrEmpty(v))
                    .Select(v => (byte)Convert.ToInt32(v))
                    .ToArray();

                serialport.Write(toSend, 0, toSend.Length);
                this.NotifyClient("Sent: " + string.Join(", ", values), false);
                return true;
            }
            return false;
        }

        // Queues an analogue request behind the response gate. The frame goes
        // to the wire immediately if nothing is outstanding; otherwise it waits
        // for NoteAnalogueResponse (the >ISE arriving) or the timeout. Panels
        // call this from Analogue() instead of writing the frame directly.
        protected void EnqueueAnalogueRequest(string frame)
        {
            lock (analogueGateLock)
            {
                analogueRequestQueue.Enqueue(frame);
                if (analogueRequestQueue.Count > 1)
                    this.NotifyClient($"Analogue request queued behind response gate (depth {analogueRequestQueue.Count})", false);
                if (analoguePumpTimer == null)
                    analoguePumpTimer = new Timer(_ => PumpAnalogueQueue(), null, Timeout.Infinite, Timeout.Infinite);
            }
            PumpAnalogueQueue();
        }

        // Called from Parse when an analogue response (>ISE) arrives — releases
        // the gate so the next queued request can go out. Safe to call on every
        // response frame, parsed or not: an unparseable answer still means the
        // panel finished with the request.
        protected void NoteAnalogueResponse()
        {
            bool release;
            lock (analogueGateLock)
            {
                release = analogueRequestInFlight;
                analogueRequestInFlight = false;
            }
            if (release)
                PumpAnalogueQueue();
        }

        private void PumpAnalogueQueue()
        {
            string frame;
            lock (analogueGateLock)
            {
                if (analogueRequestInFlight)
                {
                    double waitedMs = (DateTime.Now - analogueRequestSentAt).TotalMilliseconds;
                    if (waitedMs < AnalogueResponseTimeoutMs)
                        return;
                    this.NotifyClient($"Analogue response gate timed out after {(int)waitedMs}ms — sending next request", false);
                }
                if (analogueRequestQueue.Count == 0)
                {
                    analogueRequestInFlight = false;
                    return;
                }
                frame = analogueRequestQueue.Dequeue();
                analogueRequestInFlight = true;
                analogueRequestSentAt = DateTime.Now;
                // Re-pump shortly after the timeout in case no response ever
                // arrives and no new enqueue comes along to drive the queue.
                analoguePumpTimer?.Change(AnalogueResponseTimeoutMs + 100, Timeout.Infinite);
            }
            SendFrame(frame);
        }

        // Writes a complete frame in one serial write, under the same lock as
        // the queued-command writer. The short panel-facing frames (>IACK, >IN,
        // >IQS) used to be clocked out char-by-char via SendChar with no lock,
        // so the heartbeat timer, the parse thread and the command queue could
        // interleave characters inside each other's frames — the 2026-07-29
        // Inspire trace shows ">IACK" and ">IQS" merged into one garbage frame
        // on the wire. One write + one lock makes the frame atomic.
        protected void SendFrame(string frame)
        {
            if (serialport == null)
            {
                this.NotifyClient("No serial port configured.", false);
                return;
            }

            if (serialport?.IsOpen != true)
            {
                try
                {
                    serialport.Open();
                }
                catch (Exception ex)
                {
                    this.NotifyClient("Failed to open " + serialport.PortName +
                                      ": " + ex.Message, false);
                    return;
                }
            }

            byte[] b = Encoding.ASCII.GetBytes(frame);
            try
            {
                lock (queueLock)
                {
                    serialport.Write(b, 0, b.Length);
                }
            }
            catch (Exception ex)
            {
                // Dead handle (USB adaptor removed) — close so the next send
                // re-Opens once the port re-enumerates. Never throw: this runs
                // on the heartbeat timer and parse threads.
                this.NotifyClient("Serial write failed (adaptor removed?): " + ex.Message, false);
                try { serialport.Close(); } catch { }
                return;
            }
            this.NotifyClient("Sent to Panel: " + frame.Replace("\r", ""), false);
        }

        protected void SendChar(char ch)
        {
            if (serialport == null)
            {
                this.NotifyClient("No serial port configured.", false);
                return;
            }

            if (serialport?.IsOpen != true)
            {
                try
                {
                    serialport.Open();
                }
                catch (Exception ex)
                {
                    this.NotifyClient("Failed to open " + serialport.PortName +
                                      ": " + ex.Message, false);
                    return;
                }
            }

            // Send a single character as ASCII byte
            byte[] b = Encoding.ASCII.GetBytes(new char[] { ch });
            try
            {
                serialport.Write(b, 0, b.Length);
            }
            catch (Exception ex)
            {
                this.NotifyClient("Serial write failed (adaptor removed?): " + ex.Message, false);
                try { serialport.Close(); } catch { }
                return;
            }

            this.NotifyClient("Sent Char: " + ch + " (" + ((int)ch) + ")", false);
        }

        #region Half-duplex gated send (faithful port of the VB Notifier tmrNotifierSend discipline)
        // WHY THIS EXISTS — the "press twice" fix (2026-05-29).
        // The legacy VB Network Manager never wrote a control to the panel while a
        // frame was arriving (gbReceivingMsg): it queued the command and clocked it
        // out only in the idle gap *after* a complete inbound frame, then resent it
        // (up to twice — tmrSendTimeOut) if the panel didn't answer. The old C# path
        // (send_message -> serialsend -> ProcessQueuedCommands) wrote the whole frame
        // the instant the AMX CTRL arrived. On the half-duplex line, a write landing
        // mid inbound-frame collides and is silently lost — so the operator had to
        // press a second time to catch a clear bus. This restores the VB's two
        // guarantees: (1) only transmit when the bus is idle, (2) resend if the panel
        // doesn't answer. Whole-frame write (the VB half-duplex SendMessage path, not
        // char-by-char) — matches how send_message already assembles the frame.
        //
        // OPT-IN + ROLLBACK: only panels that set UseHalfDuplexGatedSend = true use
        // this path — the standalone Inspire and Notifier drivers.
        // Every other panel is untouched.
        // To revert a panel to the old immediate behaviour, set the flag back to false
        // (send_message then falls through to serialsend).
        //
        // NOTE FOR MIKE: this is faithful to the VB but has NOT been run against a real
        // panel yet — verify on hardware. The ack is the panel echoing our command
        // frame back byte-for-byte (the VB matched the echo text the same way,
        // PRLNetManager echo-removal); an inbound frame that doesn't match is an
        // independent panel event and leaves the command to the resend timer.
        // Tunables are the three constants below.

        // Hold transmits until the line has been quiet this long since the last byte
        // in — covers the small inter-frame gap on the half-duplex bus.
        private static readonly TimeSpan kHalfDuplexQuietGap = TimeSpan.FromMilliseconds(40);
        // Resend the in-flight command if the panel hasn't answered within this window
        // (the VB glCommandTimeOut default was ~1s).
        private static readonly TimeSpan kHalfDuplexAckTimeout = TimeSpan.FromMilliseconds(1000);
        // VB comment: "messages are tried only twice to prevent problems if the panel
        // does not respond".
        private const int kHalfDuplexMaxAttempts = 2;

        protected bool UseHalfDuplexGatedSend = false;

        private readonly object _hdLock = new object();
        private readonly Queue<byte[]> _hdQueue = new Queue<byte[]>();
        private byte[] _hdInFlight;            // current command (written or about to be), else null
        private int _hdAttempts;               // writes issued for _hdInFlight so far
        private bool _hdAwaitingAck;           // a write is outstanding; don't re-write until timeout/ack
        private bool _hdReceivingFrame;        // true while a frame is arriving (bus busy)
        private DateTime _hdLastRx = DateTime.MinValue;
        private bool _hdLastFrameWasEcho;      // set when a complete frame released an in-flight command

        /// <summary>True when the most-recently-completed inbound frame was the panel's echo of a
        /// service-sent command, not an independently-generated panel event. Parse overrides should
        /// check this after calling NoteHalfDuplexReceive(true) and skip event processing if true.</summary>
        protected bool ReceivedFrameWasCommandEcho => _hdLastFrameWasEcho;
        private Timer _hdTimer;                // quiet-gap re-check + ack-timeout, single-shot

        /// <summary>
        /// Queue a fully-assembled frame (incl. checksum + CR) for half-duplex send.
        /// The frame is written only when the bus is idle, and resent up to
        /// kHalfDuplexMaxAttempts if the panel doesn't answer. Multiple queued frames
        /// (e.g. a bulk multi-device disable) are sent one at a time, in order.
        /// </summary>
        protected void HalfDuplexSend(string frame)
        {
            byte[] bytes = Encoding.ASCII.GetBytes(frame);
            lock (_hdLock)
            {
                _hdQueue.Enqueue(bytes);
                this.NotifyClient($"Half-duplex: queued (queue size {_hdQueue.Count})", false);
                TryDrainHalfDuplex_NoLock();
            }
        }

        /// <summary>
        /// Receive-side hook. Call with frameComplete=false the moment bytes start
        /// arriving (bus busy) and frameComplete=true — passing the frame text —
        /// when a full '\r'-terminated frame has been received (the post-frame idle
        /// gap). A frame matching the in-flight command is its echo and acks it;
        /// any other frame is an independent panel event and leaves the command
        /// to the resend timer.
        /// </summary>
        protected void NoteHalfDuplexReceive(bool frameComplete, string frame = null)
        {
            if (!UseHalfDuplexGatedSend) return;
            lock (_hdLock)
            {
                _hdLastRx = DateTime.Now;
                if (!frameComplete)
                {
                    _hdReceivingFrame = true;   // mid inbound frame — hold all transmits
                    return;
                }

                _hdReceivingFrame = false;
                _hdLastFrameWasEcho = false;
                // On the shared half-duplex bus our own transmission loops back, so
                // the ack is an inbound frame byte-identical to the command we wrote
                // (the VB matched the echo text too — PRLNetManager echo-removal).
                // Commands are >IE frames like events, so without the match a
                // heartbeat response could false-ack, and without the echo flag the
                // looped-back command would re-enter Parse as a panel event.
                if (_hdInFlight != null && _hdAttempts > 0 && frame != null &&
                    frame.TrimEnd('\r') == Encoding.ASCII.GetString(_hdInFlight).TrimEnd('\r'))
                {
                    _hdLastFrameWasEcho = true;
                    _hdInFlight = null;
                    _hdAwaitingAck = false;
                    this.NotifyClient("Half-duplex: command acknowledged by panel", false);
                }
                // Post-frame idle gap: good moment to send the next queued command
                // (mirrors the VB EOM handler enabling tmrNotifierSend).
                TryDrainHalfDuplex_NoLock();
            }
        }

        private void TryDrainHalfDuplex_NoLock()
        {
            if (serialport?.IsOpen != true) return;

            // A write is already outstanding — let the ack (NoteHalfDuplexReceive) or the
            // timeout drive the next action. Without this guard, enqueuing a second
            // command (bulk multi-device) would re-send the in-flight one immediately.
            if (_hdAwaitingAck) return;

            if (_hdInFlight == null)
            {
                if (_hdQueue.Count == 0) return;
                _hdInFlight = _hdQueue.Dequeue();
                _hdAttempts = 0;
            }

            // Gate 1: never transmit while a frame is arriving.
            if (_hdReceivingFrame) { ArmHalfDuplexTimer(kHalfDuplexAckTimeout); return; }

            // Gate 2: wait out the inter-frame quiet gap.
            TimeSpan sinceRx = DateTime.Now - _hdLastRx;
            if (sinceRx < kHalfDuplexQuietGap)
            {
                ArmHalfDuplexTimer(kHalfDuplexQuietGap - sinceRx + TimeSpan.FromMilliseconds(5));
                return;
            }

            if (_hdAttempts >= kHalfDuplexMaxAttempts)
            {
                this.NotifyClient($"Half-duplex: no ack after {_hdAttempts} attempts, dropping command", false);
                _hdInFlight = null;
                TryDrainHalfDuplex_NoLock();   // move on to the next queued command
                return;
            }

            try
            {
                serialport.Write(_hdInFlight, 0, _hdInFlight.Length);
                _hdAttempts++;
                _hdAwaitingAck = true;
                string text = Encoding.ASCII.GetString(_hdInFlight).Replace("\r", "");
                this.NotifyClient($"{text} Sent to panel (attempt {_hdAttempts})", false);
            }
            catch (Exception ex)
            {
                this.NotifyClient("Half-duplex send failed: " + ex.Message, false);
            }
            ArmHalfDuplexTimer(kHalfDuplexAckTimeout);   // wait for the panel to answer
        }

        private void ArmHalfDuplexTimer(TimeSpan due)
        {
            // On fire, clear the awaiting-ack guard so TryDrain can resend the in-flight
            // command (if attempts remain) or write the next queued one. Harmless when the
            // timer was armed only as a quiet-gap re-check (guard is already false).
            _hdTimer ??= new Timer(_ =>
            {
                lock (_hdLock) { _hdAwaitingAck = false; TryDrainHalfDuplex_NoLock(); }
            });
            _hdTimer.Change(due, Timeout.InfiniteTimeSpan);
        }
        #endregion

        protected void serialsend(string toSend)
        {
            serialsend(Encoding.ASCII.GetBytes(toSend));
        }

        protected void send_response_amx(int evnum, string message1, string message2, string message3 = "")
        {
            string friendlymessage = message2 + (message3.Length > 0 ? (" " + message3) : "");
            this.NotifyClient(friendlymessage, false);
            CSAMXSingleton.CS.SendAlarmToAMX(evnum, message1, message2, message3);
            CSAMXSingleton.CS.FlushMessages();
        }

        protected void send_response_amx_disable(int evnum, string message1, string message2, string message3, bool on)
        {
            string friendlymessage = message2 + (message3.Length > 0 ? (" " + message3) : "");
            this.NotifyClient(friendlymessage, false);
            CSAMXSingleton.CS.SendAlarmToAMX_disable(evnum, message1, message2, message3, on);
            CSAMXSingleton.CS.FlushMessages();
        }

        // CSV passedvalues format is "node,loop,zone,device". Defaults match the
        // historic init values (node=1, others=0) so missing slots behave as before.
        protected static void ParsePassedValues(string passedvalues, out int node, out int loop, out int zone, out int device)
        {
            node = 1; loop = 0; zone = 0; device = 0;
            string[] parts = (passedvalues ?? "").Split(',');
            if (parts.Length > 0) int.TryParse(parts[0], out node);
            if (parts.Length > 1) int.TryParse(parts[1], out loop);
            if (parts.Length > 2) int.TryParse(parts[2], out zone);
            if (parts.Length > 3) int.TryParse(parts[3], out device);
        }
        #endregion

        #region Private Methods

        private void amxsend(NwmData type, string text, int inputtype, bool on, int node = 0, int loop = 0, int device = 0)
        {
            //int amxoffset = 0; // 0 amxlight

            int evnum = CSAMXSingleton.CS.MakeInputNumber(node, loop, device, inputtype, on);

            CSAMXSingleton.CS.WriteData(type, evnum, text, "", "");
            CSAMXSingleton.CS.FlushMessages();
        }

        private void amxalarm(string text, int inputtype, bool on, int node = 0, int loop = 0, int device = 0)
        {
            //int amxoffset = 0; // 0 amxlight

            int evnum = CSAMXSingleton.CS.MakeInputNumber(node, loop, device, inputtype, on);

            CSAMXSingleton.CS.SendAlarmToAMX(evnum, "", "", text);
            CSAMXSingleton.CS.FlushMessages();
        }

        public void TryReconnect()
        {
            try
            {
                if (!SerialPortIsOpen())
                {
                    if (serialport != null)
                    {
                        serialport.Open();
                    }
                }
            }
            catch (Exception ex)
            {
                // A dead port makes this fire on every reconnect attempt — log to
                // the file only so the failure loop is visible without UI noise.
                this.NotifyClient("Serial reconnect failed: " + ex.Message, false);
            }
        }
        #endregion
    }
}
