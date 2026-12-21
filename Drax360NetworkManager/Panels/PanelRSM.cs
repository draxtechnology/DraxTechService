
#region usings
using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
#endregion

namespace DraxTechnology.Panels
{
    internal class PanelRSM : AbstractPanel
    {
        #region constants
        const byte kheartbeatdelayseconds = 60;
        // Wire-format field separator. VB6: 'Global Const sepCHAR = 199' — that's
        // 'Ç' (0xC7). NOT ';'. Outgoing ACKs must use this byte or the panel rejects.
        const char kSeparator = 'Ç';
        // AMX writes Current.Nwm under its own root (C:\AMX1\Temp), not under
        // this instance's NWM{n} folder, so read it from there like the service.
        string CURRENTNWMDATAFILE => Path.Combine(AmxFolders.Root(BaseFolder), "Temp", "Current.Nwm");

        #endregion

        #region message field offsets (mirror VB RSMenum.mField)
        const int F_MessageType = 0;
        const int F_MessageID = 1;
        const int F_ModuleNumber = 2;
        const int F_SerialNumber = 3;
        const int F_ModuleType = 4;
        const int F_NodeNum = 5;
        const int F_LoopNum = 6;
        const int F_Address = 7;
        const int F_SubAddress = 8;
        const int F_OnOff = 9;
        const int F_EventType = 10;
        const int F_DeviceType = 11;
        const int F_Extension = 12;
        const int F_Text = 13;
        const int F_Extension2 = 14;
        #endregion

        #region poll field offsets (mirror VB RSMenum.mPollField)
        const int P_Options = 7;
        #endregion

        #region SPX extension codes (mirror VB RSMenum.evext)
        const int SPX_RST1TO14 = 1;
        const int SPX_RST0TO14 = 2;
        const int SPX_RST0TO14NOT4 = 3;
        const int SPX_RST0TO15 = 4;
        #endregion

        #region Module-Options SET path codes (authoritative RSMenum.bas integers)
        const int OPT_PanelNumbers  = 19;   // setgetPanelNumbers (master panel ID — Ç-joined list)
        const int OPT_ReverseInputs = 27;   // setgetReverseInputs (set via CMD, read back as GAK)
        const int OPT_Restart       = 199;  // setgetRESTART
        const int CMD_GetReverseInputs = 43;
        const int CMD_SetReverseInputs = 44;
        // VB6 frmRSMProperties.Form_Unload sends "554" for the restart param; the
        // enum comment says "544" but the shipping code always transmits "554",
        // so the firmware checks for "554".
        const string RESTART_PARAM = "554";
        #endregion

        // DXC global reset queue — mirrors VB6 clsResetQueue (Phil Spooner, 2015).
        // Tracks active ON events per AMX node for DX/NO/PE/KE module types so that
        // when a panel-reset signal arrives, any stale pre-reset alarms are auto-
        // cleared in AMX rather than lingering. Only while the Setup page's "DX/Pearl/Kentec
        // Global Reset" is ticked ([SetUp] DXCReset; unset = off, as the VB).
        //
        // Key: AMX node number (ModuleNumber + Offset). Value: set of (loop, address,
        // inputType) tuples recorded while events were active.
        private readonly Dictionary<int, HashSet<(int loop, int address, int inputType)>> _dxcResetQueue
            = new Dictionary<int, HashSet<(int, int, int)>>();
        private readonly object _dxcLock = new object();

        // Excluded type-15 status addresses — not tracked in the reset queue.
        // Default mirrors VB6 [DX] StatExclude default: "16,93,103,106,92,14,12,42,45,47".
        // Configurable via RSMMan.ini [DX] StatExclude (not yet wired — ini loading pending).
        private static readonly HashSet<int> _dxcStatusExclusions
            = new HashSet<int> { 16, 93, 103, 106, 92, 14, 12, 42, 45, 47 };

        // Reset-signal addresses per module type (VB6 RSMNetManager.bas:506/519/532/545).
        // Returns true and populates amxNode when the event is a panel-reset trigger.
        private bool IsDxcResetSignal(string moduleType, int loopNum, int address, int inputType)
        {
            if (loopNum != 0 || inputType != 15) return false;
            switch (moduleType)
            {
                case "DX": case "NO": case "PE": return address == 100;
                case "KE":                        return address == 105;
                default: return false;
            }
        }

        private void DxcTrackEvent(int amxNode, int loop, int address, int inputType)
        {
            lock (_dxcLock)
            {
                if (!_dxcResetQueue.TryGetValue(amxNode, out var set))
                {
                    set = new HashSet<(int, int, int)>();
                    _dxcResetQueue[amxNode] = set;
                }
                set.Add((loop, address, inputType));
            }
        }

        private void DxcResetEvents(int amxNode)
        {
            List<(int loop, int address, int inputType)> toReset;
            lock (_dxcLock)
            {
                if (!_dxcResetQueue.TryGetValue(amxNode, out var set) || set.Count == 0)
                    return;
                toReset = new List<(int, int, int)>(set);
                set.Clear();
            }

            this.NotifyClient($"DXC global reset for AMX node {amxNode}: clearing {toReset.Count} event(s)", false);
            foreach (var (loop, address, inputType) in toReset)
            {
                int evnum = CSAMXSingleton.CS.MakeInputNumber(amxNode, loop, address, inputType, false);
                CSAMXSingleton.CS.SendResetToAMX(evnum);
            }
            CSAMXSingleton.CS.FlushMessages();
        }

        #region per-module state (in-memory; no config)
        private class ModuleState
        {
            public int ModuleNumber;
            public string LastKnownIP = "";
            public string FriendlyName = "";
            public string Site = "";   // friendly Site label from devices.json (matched by IP)
            public string ModuleType = "";
            public string SerialNumber = "";
            public DateTime LastRX = DateTime.MinValue;
            public long RXmessages;
            // Status-page fields (mirror VB6 frmRSMProperties Status page rows).
            // OnlineAt   = time the node last transitioned offline→online (set on the
            //              edge in CheckNodeOnlineStatus); blank until first contact.
            // TXmessages = count of CMD packets we've written to this module (SendCommand).
            // LastRestart= timestamp of the most recent module-restart EVT we parsed.
            public DateTime OnlineAt = DateTime.MinValue;
            public long TXmessages;
            public DateTime LastRestart = DateTime.MinValue;
            public readonly Dictionary<int, string> ZoneTexts = new Dictionary<int, string>();
            public string ModuleOptions = "";

            // Fields populated from GAK responses (VB6 clsRSM properties set in
            // RSMNetManager.bas:881-940). Only fields the service actually uses or
            // exposes in diagnostics; Properties dialog fields deferred until client UI.
            public string DHCPName      = "";
            public string ConfiguredIP  = "";  // setgetIPAddress (not the same as LastKnownIP)
            public string SubnetMask    = "";
            public string Gateway       = "";
            public string SoftwareVersion = "";
            public string MasterPanelID = "";
            public string ReportsTo1    = "";
            public string ReportsTo2    = "";
            public string ReverseInputs = "";
            public int    RequestPort   = 0;

            // Tracks the last AMX-reported online/offline state so the heartbeat
            // can detect transitions and only fire once per edge — not on every tick.
            // null = never reported (first heartbeat determines initial state).
            public bool? LastReportedOnline = null;

            // Set when a kickstart has been attempted for the current silence
            // episode; cleared on the next successful RX so it fires only once
            // per gap rather than on every heartbeat tick.
            public bool KickstartSent = false;

            // Set by Parse when bytes arrive on this module's TCP connection,
            // cleared by UnregisterStream when the connection closes. Used for
            // outbound commands (Evacuate/Silence/Reset/etc.).
            public NetworkStream Stream;
            public readonly object WriteLock = new object();

            // Outbound command queue (VB6 clsCommandQueue), guarded by WriteLock: one
            // command in flight per node, removed on CAK/ACK, sent again after a NAK or
            // when no reply comes, dropped once it expires.
            public readonly List<QueuedCommand> Commands = new List<QueuedCommand>();
            public int WaitingAckId;                 // 0 = nothing in flight
            public DateTime SentAt = DateTime.MinValue;
            public DateTime AttentionAt = DateTime.MinValue;

            // Listed as in use in the VB node files (Data\*.rsm), so it is expected to
            // talk: one that never does raises a comms fail (VB clsRSM.InUse).
            public bool Expected;
            public DateTime ExpectedSince = DateTime.MinValue;
        }

        private class QueuedCommand
        {
            public int MessageID;
            public string Body;
            public string Label;
            public DateTime Expiry;
            public int Sends;
        }

        // VB6 CmdQ.Add(..., ExpirySeconds = 120, ...) for every command.
        private const int kCommandExpirySeconds = 120;
        // No CAK/ACK within this long: send the same command again.
        private const int kAckTimeoutSeconds = 10;
        // VB6 GetAttention blocks a repeat to the same address for 2 s; a little longer
        // here as the connect itself can take a moment.
        private const int kAttentionGapSeconds = 3;
        // VB6 [Setup] BasePort default: where a module listens for "???" if it hasn't
        // reported its own request port.
        private const int kBasePort = 1471;
        private System.Threading.Timer command_timer;
        private int commandTimerBusy;
        private const int kStatusCheckSeconds = 15;
        private System.Threading.Timer status_timer;
        private int statusTimerBusy;
        private readonly Dictionary<int, ModuleState> modules = new Dictionary<int, ModuleState>();
        private readonly object modulesLock = new object();

        // Outbound message ID counter. Wraps within int range; the panel only
        // requires uniqueness within the small in-flight window.
        private int nextMessageID = 1;
        private readonly object messageIDLock = new object();

        // Devices loaded from client's devices.json, keyed by IP address.
        // Mirrors the PanelEmail pattern of reading client config at startup.
        private readonly Dictionary<string, ClientDevice> devicesByIP =
            new Dictionary<string, ClientDevice>(StringComparer.OrdinalIgnoreCase);
        #endregion

        public override string FakeString
        {
            get { return ""; }
        }
        public override string PanelVersion => "1.0.0.0";

        public PanelRSM(string baselogfolder, string identifier) : base(baselogfolder, identifier, "RSMMan", "RSM")
        {
            if (!String.IsNullOrEmpty(identifier))
            {
                heartbeat_timer = new System.Threading.Timer(heartbeat_timer_callback, this.Identifier, 500, kheartbeatdelayseconds * 1000);
                this.Offset = ReadAmxOffset();
                // Log the resolved offset at startup — a wrong offset shows up as
                // AMX node mismatches (events on wrong node / Reset can't find module).
                // If this logs 0 but RSMMan.ini sets giAmx1Offset, the ini is not being read.
                this.NotifyClient($"PanelRSM startup: giAmx1Offset={this.Offset} (section [{ksettingsetupsection}]).", false);
                LogSetupSettings("startup");
                PassNWMDataToAMX1();
                LoadDevices();
                LoadConfiguredNodes();
                // VB6 tmrCmdProcess: walk the queues once a second.
                command_timer = new System.Threading.Timer(_ => ProcessCommandQueues(), null, 1000, 1000);
                // VB6 tmrProcess (~17 s): node timeouts are checked often enough for
                // the shortest Node Timeout (60 s) to be honoured, not once a minute.
                status_timer = new System.Threading.Timer(_ => RunNodeStatusCheck(), null, kStatusCheckSeconds * 1000, kStatusCheckSeconds * 1000);
            }
        }

        #region RSM Setup page ([SetUp] in RSMMan.ini, VB frmRSMSetUP)
        // Read on each use, so a Setup Save takes effect without a restart. Defaults
        // are the VB's ReadFromIniFile defaults (RSMNetManagerSubs.bas LoadRSMNWMData).
        private bool SetupFlag(string key, bool whenUnset)
        {
            string v = base.GetSetting<string>(ksettingsetupsection, key);
            if (string.IsNullOrWhiteSpace(v)) return whenUnset;
            v = v.Trim();
            return v != "0" && !v.Equals("False", StringComparison.OrdinalIgnoreCase);
        }

        // "Add Zone Numbers (if available)": zone text goes to AMX as "001 - text",
        // or "Zone 001" when the panel has sent no text for the zone (VB GetZoneText).
        private bool ZoneNumbersOn => SetupFlag("ZoneTexts", true);
        // "Automatically Populate Isolation List" (VB giIsolationsList).
        private bool IsolationListOn => SetupFlag("Isolations", true);
        // "DX/Pearl/Kentec Global Reset" (VB giDXCReset).
        private bool DxcResetOn => SetupFlag("DXCReset", false);

        // "RSM Node Timeout": the ini holds the list position, as the VB wrote it
        // (cboTimeout.ListIndex). The VB list reads 60 s, 90 s, 2, 3, 5, 10, 20 and
        // 30 minutes; its Case 7 gave 2400 s for "30 minutes", 1800 is used here so
        // the timeout is what the screen says.  Unset = position 1 (90 s), any other
        // value = 60 s, as the VB.
        private static readonly int[] kNodeTimeoutSeconds = { 60, 90, 120, 180, 300, 600, 1200, 1800 };
        private int NodeTimeoutSeconds
        {
            get
            {
                string v = base.GetSetting<string>(ksettingsetupsection, "Timeout");
                if (string.IsNullOrWhiteSpace(v)) return kNodeTimeoutSeconds[1];
                return int.TryParse(v.Trim(), out int i) && i >= 0 && i < kNodeTimeoutSeconds.Length
                    ? kNodeTimeoutSeconds[i] : 60;
            }
        }

        // AMX offset: giAmx1Offset, the C# key the Setup page writes; when that is
        // unset, the VB's AmxAddress, so a site upgraded from the VB keeps its offset.
        private int ReadAmxOffset()
        {
            string v = base.GetSetting<string>(ksettingsetupsection, "giAmx1Offset");
            if (string.IsNullOrWhiteSpace(v))
                v = base.GetSetting<string>(ksettingsetupsection, "AmxAddress");
            return int.TryParse(v?.Trim(), out int offset) ? offset : 0;
        }

        private void LogSetupSettings(string when)
        {
            this.NotifyClient(
                $"PanelRSM settings ({when}): offset={this.Offset} zoneNumbers={ZoneNumbersOn} " +
                $"isolationList={IsolationListOn} globalReset={DxcResetOn} nodeTimeout={NodeTimeoutSeconds}s", false);
        }

        // The offset is held in a field, so a Setup Save re-reads it here.
        public override void SettingsSaved()
        {
            this.Offset = ReadAmxOffset();
            LogSetupSettings("setup saved");
        }
        #endregion

        private void LoadDevices()
        {
            Paths.MigrateLegacyFile("devices.json");
            string jsonPath = Paths.GetFile("devices.json");

            if (!File.Exists(jsonPath))
            {
                base.NotifyClient($"PanelRSM: devices file not found ({jsonPath})", false);
                return;
            }

            try
            {
                string json = File.ReadAllText(jsonPath, Encoding.UTF8);
                var raw = JsonSerializer.Deserialize<List<ClientDevice>>(json,
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                if (raw == null) return;

                foreach (var d in raw)
                {
                    string ip = (d.IP ?? string.Empty).Trim();
                    if (string.IsNullOrEmpty(ip)) continue;
                    devicesByIP[ip] = d;
                }

                base.NotifyClient($"PanelRSM: loaded {devicesByIP.Count} device(s) from {jsonPath}", false);
            }
            catch (Exception ex)
            {
                base.NotifyClient($"PanelRSM: error loading devices — {ex.Message}", false);
            }
        }

        public byte[] Parse(byte[] buffer, string clientIP, NetworkStream stream, out int parsedModuleNumber)
        {
            parsedModuleNumber = 0;

            string hexData = BitConverter.ToString(buffer).Replace("-", " ");
            this.NotifyClient($"[{clientIP}] RX: {hexData}", false);

            string decoded = decodedata(buffer);
            this.NotifyClient($"[{clientIP}] DECODED: {decoded}", false);

            // strip trailing checksum-error annotation if present
            int chkIdx = decoded.IndexOf("[CHECKSUM ERROR");
            if (chkIdx >= 0)
            {
                decoded = decoded.Substring(0, chkIdx).Trim();
            }

            string[] parts = decoded.Split(kSeparator);
            if (parts.Length < 3)
            {
                return new byte[0];
            }

            string messageType = parts[F_MessageType];
            int messageID = ParseInt(GetField(parts, F_MessageID));
            int moduleNumber = ParseInt(GetField(parts, F_ModuleNumber));
            string moduleType = GetField(parts, F_ModuleType);
            string serialNumber = GetField(parts, F_SerialNumber);

            parsedModuleNumber = moduleNumber;
            ModuleState state = TouchModule(moduleNumber, clientIP, moduleType, serialNumber, stream);

            string ack;
            switch (messageType)
            {
                case "EVT":
                    HandleEVT(state, parts);
                    ack = $"ACK{kSeparator}{moduleNumber}{kSeparator}{messageID}";
                    break;

                case "POL":
                    HandlePOL(state, parts);
                    // PAK reply. Licence enforcement has been removed for now, so we
                    // always report status 3 ("licensed") — the module never
                    // self-restricts on our account. Revisit once licence handling is
                    // verified against a real panel.
                    ack = $"PAK{kSeparator}{moduleNumber}{kSeparator}{messageID}{kSeparator}3";
                    break;

                case "ZTX":
                    HandleZTX(state, parts);
                    ack = $"ACK{kSeparator}{moduleNumber}{kSeparator}{messageID}";
                    break;

                case "ANA":
                    HandleANA(state, parts);
                    ack = $"ACK{kSeparator}{moduleNumber}{kSeparator}{messageID}";
                    break;

                case "SPX":
                    HandleSPX(state, parts);
                    ack = $"ACK{kSeparator}{moduleNumber}{kSeparator}{messageID}";
                    break;

                case "GAK":
                    HandleGAK(state, parts);
                    return new byte[0];

                case "CAK":
                case "SAK":
                case "ACK":
                    // The panel has the command: take it off the queue, send the next.
                    OnCommandReply(state, messageID, accepted: true);
                    return new byte[0];

                case "NAK":
                    // Refused: VB6 keeps it queued and tries again.
                    OnCommandReply(state, messageID, accepted: false);
                    return new byte[0];

                default:
                    this.NotifyClient($"Unknown message type '{messageType}' from module {moduleNumber}", false);
                    ack = $"ACK{kSeparator}{moduleNumber}{kSeparator}{messageID}";
                    break;
            }

            return scrambleandencodemessage(ack);
        }

        #region message handlers

        private void HandleEVT(ModuleState state, string[] parts)
        {
            int loopNum = ParseInt(GetField(parts, F_LoopNum));
            int address = ParseInt(GetField(parts, F_Address));
            int onOff = ParseInt(GetField(parts, F_OnOff));
            int inputType = ParseInt(GetField(parts, F_EventType));
            string deviceText = GetField(parts, F_Text).Trim();
            int extension = ParseInt(GetField(parts, F_Extension));
            int extension2 = ParseInt(GetField(parts, F_Extension2));

            // Zone derivation differs by module type (mirrors VB)
            int zone;
            if (state.ModuleType == "ZI" || state.ModuleType == "MZ")
                zone = extension;
            else
                zone = extension + (256 * extension2);

            // Device-type field: literal text if prefixed with $, otherwise look up
            // by numeric code (Ziton modules use a different table keyed on hex).
            string rawDevType = GetField(parts, F_DeviceType);
            string sDeviceType;
            if (rawDevType.StartsWith("$"))
            {
                sDeviceType = rawDevType.Substring(1);
            }
            else
            {
                int devTypeCode = ParseInt(rawDevType);
                if (state.ModuleType == "ZI")
                    sDeviceType = RsmLookups.GetZitonDeviceType(devTypeCode, inputType, extension2);
                else
                    sDeviceType = RsmLookups.GetDeviceType(devTypeCode, state.ModuleType);
            }

            // Truncate device text per module type (VB rules)
            int maxTextLen = (state.ModuleType == "AD") ? 26 : 40;
            if (deviceText.Length > maxTextLen)
                deviceText = deviceText.Substring(0, maxTextLen);

            // Status-15 events (LoopNum=0, InputType=15) get a fixed device-text override.
            // Module-restart rows additionally shift the prior deviceText into sDeviceType
            // (typically the firmware version reported on startup).
            if (loopNum == 0 && inputType == 15)
            {
                string statusText = RsmLookups.GetStatusText(state.ModuleType, address, onOff);
                if (statusText != null)
                {
                    if (RsmLookups.IsModuleRestart(state.ModuleType, address))
                    {
                        sDeviceType = deviceText;
                        // Status-page "Last Recorded Restart" (VB6 RSM.LastRestartTime).
                        state.LastRestart = DateTime.Now;
                    }
                    deviceText = statusText;
                }
            }

            // Pull cached zone text from prior ZTX (or contact-text override for status 200)
            string zoneText = "";
            bool haveZoneText;
            lock (state.ZoneTexts)
            {
                haveZoneText = state.ZoneTexts.TryGetValue(zone, out string zt);
                if (haveZoneText) zoneText = zt;
            }
            // Setup "Add Zone Numbers (if available)" (VB GetZoneText): the zone number
            // goes in front of the panel's text, or stands alone as "Zone 001".
            if (zone > 0 && ZoneNumbersOn)
                zoneText = haveZoneText ? $"{zone:000} - {zoneText}" : $"Zone {zone:000}";
            if (inputType == 15 && address == 200)
            {
                zoneText = "Contact Your Fire Alarm Maintainer";
            }

            // onOff=2 means ON + one-shot (VB6 RSMNetManager.bas:493-496).
            // Capture the flag before normalising so ForceEvmAttribute can be
            // called after the alarm is written (VB6 line 736).
            bool oneShot = onOff == 2;
            bool on = onOff != 0;

            // VB NodeInUse override: events from a module whose IP isn't in the
            // configured device list are routed to address 248 with input-type 15
            // ("Event from a node that is not in use") so AMX can flag them.
            // We use the in-memory devicesByIP loaded from the client's devices.json
            // as the "in use" list — empty list means no filtering.
            if (devicesByIP.Count > 0
                && !string.IsNullOrEmpty(state.LastKnownIP)
                && !devicesByIP.ContainsKey(state.LastKnownIP))
            {
                loopNum = 0;
                address = 248;
                inputType = 15;
                deviceText = "Event from a node that is not in use";
                sDeviceType = "";
                zoneText = "";
            }

            // DXC global reset queue — mirrors VB6 RSMNetManager.bas:502-591.
            // giDXCReset defaults to 0 (off) in the ini [Setup] DXCReset.
            // When enabled, tracks active ON events for DX/NO/PE/KE modules so a
            // panel-reset signal auto-clears any stale pre-reset alarms in AMX.
            // Gated on the Setup page's "DX/Pearl/Kentec Global Reset" tick.
            int amxNodeDxc = state.ModuleNumber + Offset;
            switch (DxcResetOn ? state.ModuleType : "")
            {
                case "DX": case "NO": case "PE": case "KE":
                    if (on)
                    {
                        if (IsDxcResetSignal(state.ModuleType, loopNum, address, inputType))
                        {
                            DxcResetEvents(amxNodeDxc);
                        }
                        else if (inputType != 4  // isolations don't belong in the reset queue
                            && (inputType != 15 || !_dxcStatusExclusions.Contains(address)))
                        {
                            DxcTrackEvent(amxNodeDxc, loopNum, address, inputType);
                        }
                    }
                    break;
            }

            int evnum = CSAMXSingleton.CS.MakeInputNumber(state.ModuleNumber + Offset, loopNum, address, inputType, on);
            CSAMXSingleton.CS.SendAlarmToAMX(evnum, deviceText, sDeviceType, zoneText);

            // One-shot: tell AMX to auto-clear this event after display rather than
            // leaving it as a persistent alarm. Mirrors VB6 RSMNetManager.bas:735-737:
            //   If bOneShot = True Then NwmForceEvmAttribute(tStr, EventNumber, 13, 1)
            // Attribute 13 = momentary/one-shot; value 1 = set.
            if (oneShot)
                CSAMXSingleton.CS.ForceEvmAttribute(evnum, 13, 1);

            // Isolation list — mirrors VB6 RSMNetManager.bas:740-744:
            //   If giIsolationsList <> 0 Then
            //     If InputType = 4 And LoopNum <> 0 Then
            //       WriteNWMData(tStr, 2, EventNumber, ...)
            // giIsolationsList defaults to 1 (enabled) from the ini. The second
            // write with eventtype=2 (IsolationToAmx) populates the AMX isolation
            // list so operators can see which devices are currently isolated.
            // LoopNum=0 events are panel-wide status messages, not device isolations.
            if (IsolationListOn && inputType == 4 && loopNum != 0)
                CSAMXSingleton.CS.SendAlarmToAMX_disable(evnum, deviceText, sDeviceType, zoneText, on);

            CSAMXSingleton.CS.FlushMessages();

            this.NotifyClient($"EVT {Label(state)} L{loopNum} A{address} type={inputType} on={on}{(oneShot ? " oneshot" : "")} text='{deviceText}' devtype='{sDeviceType}' zone={zone}", false);
        }

        private void HandlePOL(ModuleState state, string[] parts)
        {
            // Licence fields (expiry, panels-allowed, computed status) were removed
            // pending real-panel verification; we still read the module options the
            // poll carries, and the PAK reply reports "licensed" unconditionally.
            state.ModuleOptions = GetField(parts, P_Options);
            this.NotifyClient(
                $"POL {Label(state)} type={state.ModuleType} options={state.ModuleOptions}", false);
        }

        // Mirrors VB6 RSMNetManager.bas:881-940. GAK is the module's reply to a
        // GET command the manager sent. The message layout (mSetOption enum,
        // RSMenum.bas:69-78) is:
        //   parts[0]=GAK  [1]=MsgID  [2]=Node  [3]=Serial  [4]=ModuleType
        //   parts[5]=OptionNumber (optSetGet enum)  [6]=OptionString (value)
        // We store the fields that matter for diagnostics and the Properties panel;
        // unrecognised option numbers are logged and ignored.
        private void HandleGAK(ModuleState state, string[] parts)
        {
            const int G_OptionNumber = 5;
            const int G_OptionValue  = 6;

            int optionNumber = ParseInt(GetField(parts, G_OptionNumber));
            string value     = GetField(parts, G_OptionValue);

            // Raw-frame trace: confirms the panel actually replied to the GET
            // batch and shows the unparsed option field. If these lines never
            // appear after a "sent N GET(s)" line the node isn't answering; if
            // they appear with an optionNumber outside OptionGetList it's a
            // mapping problem, not a connectivity one.
            this.NotifyClient(
                $"GAK frame {Label(state)}: [{string.Join(" | ", parts)}]", false);

            // optSetGet enum values are the authoritative RSMenum.bas integers
            // (verified against the legacy source). Earlier revisions had three
            // wrong here — Name4 was 14 (that's setgetPort), Listening Port was
            // 16 (that's setgetPortUDP) and Software Version was 31 — so those
            // fields never stored. Corrected to 13 / 15 / 26.
            switch (optionNumber)
            {
                case 2:  state.DHCPName        = value; break;          // setgetDHCPName (2)
                case 3:  state.ConfiguredIP    = value; break;          // setgetIPAddress (3)
                case 4:  state.SubnetMask      = value; break;          // setgetSubnetMask (4)
                case 5:  state.Gateway         = value; break;          // setgetGateway (5)
                case 6:  state.ReportsTo1      = value; break;          // setgetReport1 (6)
                case 7:  state.ReportsTo2      = value; break;          // setgetReport2 (7)
                case 13: state.ReverseInputs   = value; break;          // setgetName4 (13) — carries reverse-inputs / per-type option on read-back
                case 15: state.RequestPort     = ParseInt(value); break;// setgetPortlistening (15)
                case 19: state.MasterPanelID   = value; break;          // setgetPanelNumbers (19)
                case 26: state.SoftwareVersion = value; break;          // setgetSoftwareVersion (26)
                default:
                    this.NotifyClient($"GAK {Label(state)} option={optionNumber} value='{value}' (unhandled)", false);
                    return;
            }

            this.NotifyClient($"GAK {Label(state)} option={optionNumber} value='{value}'", false);
        }

        private void HandleZTX(ModuleState state, string[] parts)
        {
            // VB: Zone = Val(Ext2) + (256 * Val(Ext))
            int extension = ParseInt(GetField(parts, F_Extension));
            int extension2 = ParseInt(GetField(parts, F_Extension2));
            int zone = extension2 + (256 * extension);
            string text = GetField(parts, F_Text);
            lock (state.ZoneTexts)
            {
                state.ZoneTexts[zone] = text;
            }
            this.NotifyClient($"ZTX {Label(state)} zone={zone} text='{text}'", false);
        }

        private void HandleANA(ModuleState state, string[] parts)
        {
            int loopNum = ParseInt(GetField(parts, F_LoopNum));
            int address = ParseInt(GetField(parts, F_Address));
            int subAddress = ParseInt(GetField(parts, F_SubAddress));
            string value = GetField(parts, F_Text).Trim();
            string mode = GetField(parts, F_Extension);

            // Mirrors VB6 RSMNetManager.bas:968-971: if the device type field starts
            // with "$" it is already a text label (strip the prefix); otherwise it is
            // a numeric code resolved via GetDeviceType — same logic as HandleEVT.
            string rawDevType = GetField(parts, F_DeviceType);
            string sDeviceType;
            if (rawDevType.StartsWith("$"))
            {
                sDeviceType = rawDevType.Substring(1);
            }
            else if (int.TryParse(rawDevType.Trim(), out int devTypeCode))
            {
                sDeviceType = RsmLookups.GetDeviceType(devTypeCode, state.ModuleType);
            }
            else
            {
                sDeviceType = rawDevType;
            }

            int panelAndOffset = state.ModuleNumber + Offset;
            string msg = $"C2M:DEVANALOG|{panelAndOffset}|{loopNum}|{address}|{subAddress}|{value}|{mode}|{sDeviceType}||||";
            AMXTransfer.Instance.SendMessage(msg);

            this.NotifyClient($"ANA {Label(state)} L{loopNum} A{address} sub={subAddress} value={value} mode={mode}", false);
        }

        private void HandleSPX(ModuleState state, string[] parts)
        {
            int loopNum = ParseInt(GetField(parts, F_LoopNum));
            int address = ParseInt(GetField(parts, F_Address));
            int extension = ParseInt(GetField(parts, F_Extension));

            int startInputType, endInputType;
            bool skipFour = false;
            switch (extension)
            {
                case SPX_RST1TO14: startInputType = 1; endInputType = 14; break;
                case SPX_RST0TO14: startInputType = 0; endInputType = 14; break;
                case SPX_RST0TO14NOT4: startInputType = 0; endInputType = 14; skipFour = true; break;
                case SPX_RST0TO15: startInputType = 0; endInputType = 15; break;
                default:
                    this.NotifyClient($"SPX module={state.ModuleNumber} unrecognised extension={extension}", false);
                    return;
            }

            int nodePlusOffset = state.ModuleNumber + Offset;
            for (int n = startInputType; n <= endInputType; n++)
            {
                if (skipFour && n == 4) continue;
                int evnum = CSAMXSingleton.CS.MakeInputNumber(nodePlusOffset, loopNum, address, n, false);
                CSAMXSingleton.CS.SendResetToAMX(evnum, "", "", "");
            }
            CSAMXSingleton.CS.FlushMessages();

            this.NotifyClient($"SPX {Label(state)} L{loopNum} A{address} reset {startInputType}..{endInputType}{(skipFour ? " (excl 4)" : "")}", false);
        }

        #endregion

        #region helpers

        private ModuleState TouchModule(int moduleNumber, string ip, string moduleType, string serialNumber, NetworkStream stream)
        {
            string friendlyName = "";
            string site = "";
            if (!string.IsNullOrEmpty(ip) && devicesByIP.TryGetValue(ip, out ClientDevice known))
            {
                friendlyName = known.Name ?? "";
                site = known.Site ?? "";
            }

            lock (modulesLock)
            {
                if (!modules.TryGetValue(moduleNumber, out ModuleState state))
                {
                    state = new ModuleState { ModuleNumber = moduleNumber };
                    modules[moduleNumber] = state;
                    string label = string.IsNullOrEmpty(friendlyName) ? "<unknown>" : friendlyName;
                    this.NotifyClient($"NEW module {moduleNumber} ({moduleType}) at {ip} — {label}", false);
                }
                state.LastKnownIP = ip;
                state.FriendlyName = friendlyName;
                state.Site = site;
                state.LastRX = DateTime.Now;
                state.KickstartSent = false; // new message received — reset for the next silence episode
                state.RXmessages++;
                if (!string.IsNullOrEmpty(moduleType)) state.ModuleType = moduleType;
                if (!string.IsNullOrEmpty(serialNumber)) state.SerialNumber = serialNumber;
                // Outbound write target for this module's connection.
                if (stream != null) state.Stream = stream;
                return state;
            }
        }

        /// <summary>
        /// Called by rsmHandleClient when the TCP connection closes. Clears the
        /// outbound write target if it's still pointing at this stream (a newer
        /// connection from the same module would have already replaced it).
        /// </summary>
        public void UnregisterStream(int moduleNumber, NetworkStream stream)
        {
            lock (modulesLock)
            {
                if (modules.TryGetValue(moduleNumber, out ModuleState state)
                    && ReferenceEquals(state.Stream, stream))
                {
                    state.Stream = null;
                    this.NotifyClient($"Disconnected {Label(state)}", false);
                }
            }
        }

        private int NextMessageID()
        {
            lock (messageIDLock)
            {
                int id = nextMessageID++;
                if (nextMessageID > 9999) nextMessageID = 1;
                return id;
            }
        }

        private static string GetField(string[] parts, int idx)
        {
            return idx < parts.Length ? parts[idx] : "";
        }

        private static string Label(ModuleState s)
        {
            return string.IsNullOrEmpty(s.FriendlyName)
                ? $"module={s.ModuleNumber}"
                : $"'{s.FriendlyName}' (module={s.ModuleNumber})";
        }

        private static int ParseInt(string s)
        {
            int.TryParse(s == null ? "" : s.Trim(), out int v);
            return v;
        }

        /// <summary>
        /// Tier-1 node snapshot for the client's RSM "Node Configuration and
        /// Status" grid (VB6 frmRSMNodes / vsfNodes). Returns the in-memory node
        /// table (≤ NwmMaxNodesRSM = 255 rows) as a JSON array, ordered by node
        /// number to match the VB grid. Node-level only — per-node device detail
        /// is a separate paged call, never bulk-shipped here. Read-only; served
        /// over the named pipe via the RSMNODES verb.
        /// </summary>
        public string BuildNodeSnapshot()
        {
            // ONLINE while messages are still arriving — last RX within 2× the
            // heartbeat period. Mirrors the VB grid's comms-driven ONLINE/OFFLINE.
            // Threshold pending confirmation with Mike.
            DateTime now = DateTime.Now;
            double onlineWindowSeconds = NodeTimeoutSeconds;

            var rows = new List<object>();
            lock (modulesLock)
            {
                var ordered = new List<ModuleState>(modules.Values);
                ordered.Sort((a, b) => a.ModuleNumber.CompareTo(b.ModuleNumber));

                foreach (ModuleState s in ordered)
                {
                    bool online = s.LastRX > DateTime.MinValue
                        && (now - s.LastRX).TotalSeconds <= onlineWindowSeconds;

                    rows.Add(new
                    {
                        node = s.ModuleNumber,
                        // Site + Name both come from the matched devices.json record
                        // (populated in TouchModule by IP). Site is empty if the node
                        // has no devices.json entry yet.
                        site = s.Site ?? "",
                        name = s.FriendlyName ?? "",
                        type = s.ModuleType ?? "",
                        typeText = ExpandModuleType(s.ModuleType),
                        status = online ? "ONLINE" : "OFFLINE",
                        messages = s.RXmessages,
                        address = s.LastKnownIP ?? ""
                    });
                }
            }

            return JsonSerializer.Serialize(rows);
        }

        /// <summary>
        /// Per-node properties snapshot for the client's RSM "Node Properties"
        /// window (VB6 frmRSMProperties — Properties / Status / Module Options
        /// pages). Returns a single JSON object for the requested node, or "{}"
        /// if the node is unknown. Read-only; served over the named pipe via the
        /// RSMNODE verb. Carries the read-only rows of all three legacy pages —
        /// the editable Module-Options SET path is a later tier.
        /// </summary>
        public string BuildNodePropertiesSnapshot(int node)
        {
            ModuleState s;
            lock (modulesLock)
            {
                if (!modules.TryGetValue(node, out s))
                    return "{}";
            }

            DateTime now = DateTime.Now;
            double onlineWindowSeconds = NodeTimeoutSeconds;
            bool online = s.LastRX > DateTime.MinValue
                && (now - s.LastRX).TotalSeconds <= onlineWindowSeconds;

            var obj = new
            {
                // ---- Properties page (all read-only) ----
                node            = s.ModuleNumber,
                site            = s.Site ?? "",
                name            = s.FriendlyName ?? "",
                type            = s.ModuleType ?? "",        // raw code (client picks the per-type option caption)
                nodeType        = ExpandModuleType(s.ModuleType),
                moduleType      = "Smart Watch",     // literal, mirrors VB6 row 4
                reportedIP      = s.LastKnownIP ?? "",
                onlineStatus    = online ? "Online" : "Offline",
                serial          = s.SerialNumber ?? "",
                moduleOptions   = s.ModuleOptions ?? "",
                softwareVersion = s.SoftwareVersion ?? "",
                lastKnownIP     = s.LastKnownIP ?? "",

                // ---- Status page (all read-only) ----
                onlineAt        = FormatTime(s.OnlineAt),
                lastMessage     = FormatTime(s.LastRX),
                rxMessages      = s.RXmessages,
                txMessages      = s.TXmessages,
                lastRestart     = FormatTime(s.LastRestart),

                // ---- Module Options page (read-only values; SET path is a later tier) ----
                dhcpName        = s.DHCPName ?? "",
                ipAddress       = s.ConfiguredIP ?? "",
                subnetMask      = s.SubnetMask ?? "",
                gateway         = s.Gateway ?? "",
                reportsTo1      = s.ReportsTo1 ?? "",
                reportsTo2      = s.ReportsTo2 ?? "",
                tcpPort         = "1471",            // literal, mirrors VB6
                listeningPort   = s.RequestPort > 0 ? s.RequestPort.ToString() : "",
                masterPanelID   = s.MasterPanelID ?? "",
                // Per-module-type option (VB6 row 12, always the setgetName4 slot;
                // caption varies by type — the client picks the label).
                reverseInputs   = s.ReverseInputs ?? "",
            };

            return JsonSerializer.Serialize(obj);
        }

        private static string FormatTime(DateTime t)
        {
            return t == DateTime.MinValue ? "" : t.ToString("dd/MM/yyyy HH:mm:ss");
        }

        /// <summary>
        /// Module type code → display label. Mirrors VB6 ExpandModuleType
        /// (RSMNetManagerSubs.bas). Unknown non-empty codes render "?" as in the VB.
        /// </summary>
        private static string ExpandModuleType(string code)
        {
            switch ((code ?? "").Trim().ToUpperInvariant())
            {
                case "MZ": return "Morley ZXe";
                case "4I": return "4 Input";
                case "12": return "12 Input";
                case "IO": return "4 I/P, 2 O/P";
                case "AD": return "Advanced MX";
                case "KE": return "Kentec";
                case "DX": return "Morley DX";
                case "NO": return "Notifier ID3000";
                case "GE": return "Gent Fire";
                case "CO": return "Coopers Fire/Easicheck";
                case "PE": return "Notifier Pearl";
                case "ZI": return "Ziton";
                default: return string.IsNullOrEmpty(code) ? "" : "?";
            }
        }

        #endregion

        #region wire-format encoding/decoding

        private byte[] scrambleandencodemessage(string message)
        {
            // Calculate checksum over message chars
            int checksum = 0;
            foreach (char c in message)
            {
                checksum += (int)c;
            }
            checksum = (checksum % 200) + 33;

            // Reverse the string then apply scramble formula
            char[] chars = message.ToCharArray();
            Array.Reverse(chars);
            string reversed = new string(chars);

            List<byte> scrambled = new List<byte>();
            for (int n = 1; n <= reversed.Length; n++)
            {
                int charValue = (int)reversed[n - 1];
                int encoded = charValue + 3 + (n % 9) + ((n % 5) * 7);
                while (encoded > 255) encoded -= 256;
                scrambled.Add((byte)encoded);
            }

            // STX + scrambled + checksum + ETX
            List<byte> fullMessage = new List<byte>();
            fullMessage.Add(0x02);
            fullMessage.AddRange(scrambled);
            fullMessage.Add((byte)checksum);
            fullMessage.Add(0x03);

            return fullMessage.ToArray();
        }

        private string decodedata(byte[] data)
        {
            if (data.Length < 3)
                return Encoding.ASCII.GetString(data);

            // Strip STX (0x02) and ETX (0x03)
            List<byte> cleanedData = new List<byte>();
            for (int i = 0; i < data.Length; i++)
            {
                if (data[i] != 0x02 && data[i] != 0x03)
                {
                    cleanedData.Add(data[i]);
                }
            }
            if (cleanedData.Count < 2)
                return "";

            int dataLength = cleanedData.Count - 1; // exclude trailing checksum
            int checksumByte = cleanedData[cleanedData.Count - 1];

            // Descramble
            StringBuilder descrambled = new StringBuilder();
            for (int n = 1; n <= dataLength; n++)
            {
                int byteValue = cleanedData[n - 1];
                int decoded = byteValue - 3 - (n % 9) - ((n % 5) * 7);
                while (decoded < 0) decoded += 256;
                while (decoded > 255) decoded -= 256;
                descrambled.Append((char)decoded);
            }

            // Reverse
            char[] chars = descrambled.ToString().ToCharArray();
            Array.Reverse(chars);
            string result = new string(chars);

            // Verify checksum
            int calculatedChecksum = 0;
            for (int n = 0; n < result.Length; n++)
            {
                calculatedChecksum += (int)result[n];
            }
            calculatedChecksum = (calculatedChecksum % 200) + 33;
            if (calculatedChecksum != checksumByte)
            {
                result += $" [CHECKSUM ERROR: Expected {checksumByte}, Got {calculatedChecksum}]";
            }

            return result;
        }

        #endregion

        #region heartbeat / lifecycle

        protected override void heartbeat_timer_callback(object sender)
        {
            base.heartbeat_timer_callback(sender);
        }

        private void RunNodeStatusCheck()
        {
            if (Interlocked.Exchange(ref statusTimerBusy, 1) == 1) return;
            try { CheckNodeOnlineStatus(); }
            catch (Exception ex) { this.NotifyClient("RSM node status check failed: " + ex.Message, false); }
            finally { Interlocked.Exchange(ref statusTimerBusy, 0); }
        }

        // Mirrors VB6 clsRSM.UpdateNodeStatus / frmRSMNetworkManager.tmrProcess_Timer.
        // Runs every kheartbeatdelayseconds (60 s) and fires a state-change event to
        // AMX on each Online→Offline or Offline→Online edge — once per transition, not
        // on every tick. Nodes that have never sent a message are skipped; there is no
        // configured in-use list yet so any module that has phoned in is monitored.
        //
        // VB6 event number:
        //   Online/Offline  : MakeInputNumber(node+offset, loop=0, addr=0, type=0) ON/OFF
        // The timeout is the Setup page's Node Timeout (VB giModuleTimeout), the same
        // window BuildNodeSnapshot uses for the grid's ONLINE/OFFLINE.
        private void CheckNodeOnlineStatus()
        {
            double onlineWindowSeconds = NodeTimeoutSeconds;
            DateTime now = DateTime.Now;

            List<ModuleState> snapshot;
            lock (modulesLock)
            {
                snapshot = new List<ModuleState>(modules.Values);
            }

            foreach (ModuleState state in snapshot)
            {
                // A node that has never talked is only watched if the node files say it
                // is in use; it then goes offline once the window passes with nothing
                // from it (before, a node silent from the start was never reported).
                DateTime heardOrExpected = state.LastRX != DateTime.MinValue ? state.LastRX
                                         : state.Expected ? state.ExpectedSince : DateTime.MinValue;
                if (heardOrExpected == DateTime.MinValue)
                    continue;

                double elapsedSeconds = (now - heardOrExpected).TotalSeconds;
                if (state.LastRX == DateTime.MinValue && elapsedSeconds <= onlineWindowSeconds)
                    continue;   // not heard yet, still within its window: no state to report
                bool isOnline = elapsedSeconds <= onlineWindowSeconds;

                // Kickstart — mirrors VB6 frmRSMNetworkManager.frm:2018-2046 tmrProcess_Timer.
                // giKickStart defaults to 1 (enabled) from [Tweaks] Kickstart=1 in the ini.
                // When a module is approaching its timeout threshold (online window minus 45s),
                // close the stale TCP stream so the module detects the disconnection and
                // reconnects, sending a fresh POL that resets LastRX. Fires once per silence
                // episode (KickstartSent guards against retrying on every heartbeat tick).
                // VB6 also queues a MuteBuzzer at this point; we omit it as the stream close
                // alone triggers the reconnect — we have no command queue to send into.
                double kickstartThreshold = onlineWindowSeconds - 45.0;
                if (isOnline
                    && elapsedSeconds > kickstartThreshold
                    && !state.KickstartSent
                    && state.Stream != null)
                {
                    state.KickstartSent = true;
                    int amxNodeK = state.ModuleNumber + Offset;
                    this.NotifyClient(
                        $"RSM node {amxNodeK} ({Label(state)}) kickstart — " +
                        $"closing stale stream after {elapsedSeconds:F0}s silence to provoke reconnect", false);
                    try { state.Stream.Close(); } catch { }
                }

                if (state.LastReportedOnline == isOnline)
                    continue;

                state.LastReportedOnline = isOnline;
                int amxNode = state.ModuleNumber + Offset;
                string label = Label(state);

                int evnum = CSAMXSingleton.CS.MakeInputNumber(amxNode, 0, 0, 0, isOnline);

                if (isOnline)
                {
                    // Record the offline→online edge time for the Status page
                    // "Online at" row (VB6 RSM.OnlineAtString).
                    state.OnlineAt = now;
                    CSAMXSingleton.CS.SendResetToAMX(evnum, state.FriendlyName, "", "Online");
                    this.NotifyClient($"RSM node {amxNode} ({label}) → ONLINE", false);
                }
                else
                {
                    CSAMXSingleton.CS.SendAlarmToAMX(evnum, state.FriendlyName, "", "Offline");
                    this.NotifyClient($"RSM node {amxNode} ({label}) → OFFLINE", false);
                }
            }
        }

        public override void StartUp(int fakemode)
        {
            if (fakemode > 0)
            {
                return;
            }
        }

        #endregion

        // POCO mirroring the client's devices.json schema
        // (Drax360Client/Panels/RSM/Device.cs): { ID: Guid, Name: string,
        // IP: string, Site: string }.
        //
        // The GUID (ID) is the record's single unique identity — Name, IP and Site
        // are mutable attributes hanging off it, not identities in their own right.
        // The service matches an incoming node to its record by the wire-reported IP
        // (the GUID is never sent over the wire, so it can't be the live-node match
        // key); empty/legacy GUIDs are therefore harmless here. Name and Site are
        // read and surfaced in the RSM node snapshot (BuildNodeSnapshot, populated in
        // TouchModule by IP). System.Text.Json ignores any unmapped field, so the
        // file stays forward-compatible if the client schema grows again.
        private class ClientDevice
        {
            public Guid ID { get; set; }
            public string Name { get; set; }
            public string IP { get; set; }
            public string Site { get; set; }
        }

        #region commands out (TX path — writes scrambled CMD packets to the
        // module's open TCP connection. Wire format mirrors VB6 MakeNewMessage:
        //   STX + Scramble("CMD;{ID};{Node};{Serial};;{cmdToPanel};{params}") + ETX

        // Mirror of VB6 cmdToPanel enum (RSMenum.bas) - COMPLETE, all 47 values,
        // so position can never drift. The numeric values are the wire protocol;
        // the VB notes it must also tie up with the RSM GLOBAL.TBH firmware enum.
        // The earlier partial copy skipped 9..36 with a miscounted comment and
        // had the four network commands one LOW (37..40 instead of 38..41) -
        // SilenceNetworkAlarms would have transmitted as EvacuateNetwork.
        // Found by two independent counts (Mike's Excel compare + ours), 2026-07-23.
        private enum CmdToPanel
        {
            MuteBuzzer = 0,
            Evacuate = 1,
            SilenceAlarms = 2,
            Reset = 3,
            ResoundAlarms = 4,
            DisableDevice = 5,
            EnableDevice = 6,
            DisableZone = 7,
            EnableZone = 8,
            CreateEventTransient = 9,
            RemoveEventTransient = 10,
            CreateEvent = 11,
            RemoveEvent = 12,
            DisablePanelSounders = 13,
            EnablePanelSounders = 14,
            DisablePanelRelays = 15,
            EnablePanelRelays = 16,
            Off = 17,
            On = 18,
            ShortPulse = 19,
            MediumPulse = 20,
            LongPulse = 21,
            ShortFlash = 22,
            MediumFlash = 23,
            LongFlash = 24,
            ExternalAcknowledgement = 25,
            ExternalFireInitiate = 26,
            ExternalAlarmInitiate = 27,
            ExternalFireCancel = 28,
            ExternalAlarmCancel = 29,
            AlertNetwork = 30,
            ResoundNetworkAlarms = 31,
            DisableGroup = 32,
            EnableGroup = 33,
            AlertPanel = 34,
            ResoundPanelAlarms = 35,
            ActivateLoopOutput = 36,
            DeActivateLoopOutput = 37,
            EvacuateNetwork = 38,
            SilenceNetworkAlarms = 39,
            MuteNetworkBuzzers = 40,
            ResetNetwork = 41,
            NetworkEvacuate = 42,
            GetReverseInputs = 43,
            SetReverseInputs = 44,
            InitInputs = 45,
            GetDeviceAnalogue = 46,
        }

        public override void Evacuate(string passedvalues) { SendCommand(CmdToPanel.Evacuate, passedvalues); }
        public override void Alert(string passedvalues) { /* no Alert verb in cmdToPanel — panels don't accept this */ }
        public override void EvacuateNetwork(string passedvalues) { SendCommand(CmdToPanel.EvacuateNetwork, passedvalues); }
        public override void Silence(string passedvalues) { SendCommand(CmdToPanel.SilenceAlarms, passedvalues); }
        public override void MuteBuzzers(string passedvalues) { SendCommand(CmdToPanel.MuteBuzzer, passedvalues); }
        public override void Reset(string passedvalues) { SendCommand(CmdToPanel.Reset, passedvalues); }
        public override void DisableDevice(string passedvalues) { SendCommand(CmdToPanel.DisableDevice, passedvalues, withDeviceParams: true); }
        public override void EnableDevice(string passedvalues) { SendCommand(CmdToPanel.EnableDevice, passedvalues, withDeviceParams: true); }
        public override void DisableZone(string passedvalues) { SendCommand(CmdToPanel.DisableZone, passedvalues, withDeviceParams: true); }
        public override void EnableZone(string passedvalues) { SendCommand(CmdToPanel.EnableZone, passedvalues, withDeviceParams: true); }
        public override void Analogue(string passedvalues) { SendCommand(CmdToPanel.GetDeviceAnalogue, passedvalues, withDeviceParams: true); }

        // optSetGet option numbers to GET when the client opens a node's
        // properties window — mirrors VB6 frmRSMProperties.GetModuleInfo,
        // trimmed to the options the C# Module-Options page actually displays.
        // Values are the authoritative RSMenum.bas optSetGet integers.
        private static readonly int[] OptionGetList =
        {
            2,   // setgetDHCPName
            3,   // setgetIPAddress
            4,   // setgetSubnetMask
            5,   // setgetGateway
            6,   // setgetReport1
            7,   // setgetReport2
            13,  // setgetName4         — reverse-inputs / per-type option read-back
            15,  // setgetPortlistening — listening port
            19,  // setgetPanelNumbers  — master panel ID
            26,  // setgetSoftwareVersion
        };

        /// <summary>
        /// Sends the Module-Options GET batch to a node so its GAK replies
        /// populate the option fields (DHCP / IP / subnet / gateway / reports /
        /// master-panel ID / software version / reverse-inputs) for the client's
        /// properties window. Mirrors VB6 frmRSMProperties.GetModuleInfo. No-ops
        /// with a log line if the node isn't known or isn't connected. Triggered
        /// by the RSMNODEGET pipe verb. Read-only request path — no SET (that's a
        /// later tier).
        /// </summary>
        public void RequestModuleOptions(int moduleNumber)
        {
            ModuleState state;
            NetworkStream stream;
            lock (modulesLock)
            {
                if (!modules.TryGetValue(moduleNumber, out state))
                {
                    this.NotifyClient($"RequestModuleOptions: module {moduleNumber} not known", false);
                    return;
                }
                stream = state.Stream;
            }
            if (stream == null)
            {
                this.NotifyClient($"RequestModuleOptions {Label(state)}: not currently connected", false);
                return;
            }

            int sent = 0;
            foreach (int option in OptionGetList)
            {
                // Wire format mirrors VB6 MakeNewMessage: GET, ID, node, serial,
                // (empty ModuleType), optionNumber — separator Ç (0xC7), then
                // scrambled + STX/ETX framed with a trailing checksum.
                string body = "GET" + kSeparator + NextMessageID() + kSeparator + moduleNumber + kSeparator
                              + (state.SerialNumber ?? "") + kSeparator + kSeparator + option;
                if (!TryWrite(state, stream, body)) return;
                sent++;
            }

            // Enumerate the option numbers actually sent so the trace can be
            // paired one-to-one against the GAK replies below. A count alone
            // can't tell "panel never answered" from "answered the wrong option".
            this.NotifyClient(
                $"RequestModuleOptions {Label(state)}: sent {sent} GET(s) options=[{string.Join(",", OptionGetList)}]",
                false);
        }

        /// <summary>
        /// Applies a Module-Options change to a node. Mirrors VB6 frmRSMSetOption:
        /// a normal option is a SET (optionNumber Ç value) followed by a confirming
        /// GET; Reverse Inputs (setgetReverseInputs) is special-cased to a CMD pair
        /// (cmdSetReverseInputs Ç value, then cmdGetReverseInputs) because the panel
        /// sets it via a command but reports it back as a GAK. Panel-number lists
        /// (setgetPanelNumbers) are comma-joined on the wire as Ç. The client owns
        /// per-option validation and Name4 padding; the value arrives wire-ready
        /// apart from the panel-number separator swap. No-ops with a log line if the
        /// node isn't connected. Triggered by the RSMSETOPT pipe verb.
        /// </summary>
        public void SetModuleOption(int moduleNumber, int optionNumber, string value)
        {
            ModuleState state;
            NetworkStream stream;
            lock (modulesLock)
            {
                if (!modules.TryGetValue(moduleNumber, out state))
                {
                    this.NotifyClient($"SetModuleOption: module {moduleNumber} not known", false);
                    return;
                }
                stream = state.Stream;
            }
            if (stream == null)
            {
                this.NotifyClient($"SetModuleOption {Label(state)}: not currently connected", false);
                return;
            }

            string serial = state.SerialNumber ?? "";
            value ??= "";

            if (optionNumber == OPT_ReverseInputs)
            {
                // Reverse Inputs — set via CMD, then read back via CMD (VB6 special-case).
                string setBody = "CMD" + kSeparator + NextMessageID() + kSeparator + moduleNumber + kSeparator
                                 + serial + kSeparator + kSeparator + CMD_SetReverseInputs + kSeparator + value;
                string getBody = "CMD" + kSeparator + NextMessageID() + kSeparator + moduleNumber + kSeparator
                                 + serial + kSeparator + kSeparator + CMD_GetReverseInputs;
                if (TryWrite(state, stream, setBody)) TryWrite(state, stream, getBody);
                this.NotifyClient($"SetModuleOption {Label(state)} ReverseInputs='{value}' (CMD {CMD_SetReverseInputs})", false);
                return;
            }

            // Panel-number lists go on the wire Ç-separated (VB6 joins with sepCHAR);
            // a single value has no comma and is unchanged.
            string wireValue = optionNumber == OPT_PanelNumbers ? value.Replace(',', kSeparator) : value;

            string setMsg = "SET" + kSeparator + NextMessageID() + kSeparator + moduleNumber + kSeparator
                            + serial + kSeparator + kSeparator + optionNumber + kSeparator + wireValue;
            string getMsg = "GET" + kSeparator + NextMessageID() + kSeparator + moduleNumber + kSeparator
                            + serial + kSeparator + kSeparator + optionNumber;
            if (TryWrite(state, stream, setMsg)) TryWrite(state, stream, getMsg);

            this.NotifyClient($"SetModuleOption {Label(state)} option={optionNumber} value='{value}'", false);
        }

        /// <summary>
        /// Restarts a node. VB6 frmRSMProperties.Form_Unload sends SET setgetRESTART
        /// Ç "554" when an option change needs a reboot; the client's standalone
        /// Restart Module button uses the same path. Triggered by RSMRESTART.
        /// </summary>
        public void RestartModule(int moduleNumber)
        {
            ModuleState state;
            NetworkStream stream;
            lock (modulesLock)
            {
                if (!modules.TryGetValue(moduleNumber, out state))
                {
                    this.NotifyClient($"RestartModule: module {moduleNumber} not known", false);
                    return;
                }
                stream = state.Stream;
            }
            if (stream == null)
            {
                this.NotifyClient($"RestartModule {Label(state)}: not currently connected", false);
                return;
            }

            string body = "SET" + kSeparator + NextMessageID() + kSeparator + moduleNumber + kSeparator
                          + (state.SerialNumber ?? "") + kSeparator + kSeparator + OPT_Restart + kSeparator + RESTART_PARAM;
            TryWrite(state, stream, body);
            this.NotifyClient($"RestartModule {Label(state)}: sent restart", false);
        }

        /// <summary>
        /// Scrambles + writes a message body to a module's open TCP stream under its
        /// write lock, bumping the TX counter. Shared by the GET/SET/restart paths.
        /// Returns false (and logs) on a write error.
        /// </summary>
        // Writes a Parse-produced ACK under the same per-module WriteLock as
        // TryWrite/SendCommand. The receive loop used to write the ack with a
        // bare WriteAsync, and a concurrent outbound command (Reset from the
        // pipe thread, say) could interleave bytes of two scrambled frames on
        // the wire — the module rejects both and the command is silently lost.
        public void WriteAck(NetworkStream stream, byte[] ack)
        {
            if (stream == null || ack == null || ack.Length == 0) return;
            ModuleState state = null;
            lock (modulesLock)
            {
                foreach (var kv in modules)
                {
                    if (ReferenceEquals(kv.Value.Stream, stream)) { state = kv.Value; break; }
                }
            }
            // Pre-registration acks (first packet) have no module state yet —
            // lock on the stream itself so two of those can't interleave either.
            object writeLock = state != null ? state.WriteLock : stream;
            lock (writeLock)
            {
                stream.Write(ack, 0, ack.Length);
                stream.Flush();
            }
        }

        private bool TryWrite(ModuleState state, NetworkStream stream, string body)
        {
            byte[] bytes = scrambleandencodemessage(body);
            lock (state.WriteLock)
            {
                try
                {
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush();
                    state.TXmessages++;
                    return true;
                }
                catch (Exception ex)
                {
                    this.NotifyClient($"Write to {Label(state)} failed: {ex.Message}", false);
                    return false;
                }
            }
        }

        /// <summary>
        /// Resolves the target module from passedvalues' first CSV field
        /// ("node,loop,zone,device") with the AMX offset applied in reverse,
        /// then writes a scrambled CMD packet to that module's open TCP
        /// connection. No-ops with a log line if the target isn't connected.
        /// </summary>
        private void SendCommand(CmdToPanel cmd, string passedvalues, bool withDeviceParams = false)
        {
            // passedvalues CSV layout (from DispatchAmxPipeCommand / handlepiperesponse):
            //   parts[0] = AMX node (= ModuleNumber + Offset)
            //   parts[1] = loop number
            //   parts[2] = zone  (0 for device commands; zone number for zone commands)
            //   parts[3] = device address
            string[] parts = string.IsNullOrEmpty(passedvalues) ? new string[0] : passedvalues.Split(',');
            int node   = parts.Length > 0 ? ParseInt(parts[0]) : 0;
            int loop   = parts.Length > 1 ? ParseInt(parts[1]) : 0;
            int zone   = parts.Length > 2 ? ParseInt(parts[2]) : 0;
            int device = parts.Length > 3 ? ParseInt(parts[3]) : 0;

            // Inbound EVTs report (Node + Offset) as the module identifier in AMX;
            // outbound commands target the raw ModuleNumber stored in ModuleState.
            int targetModule = node - this.Offset;

            ModuleState state;
            NetworkStream stream;
            lock (modulesLock)
            {
                if (!modules.TryGetValue(targetModule, out state))
                {
                    string known = modules.Count == 0 ? "none" : string.Join(", ", modules.Keys);
                    this.NotifyClient($"SendCommand {cmd}: module {targetModule} (node {node} - offset {Offset}) not known; registered modules: {known}", false);
                    return;
                }
                stream = state.Stream;
            }
            // Build the DataPacket. Wire format from VB6 MakeNewMessage / CmdQ.Add:
            //   panel-wide  : cmdEnum
            //   device/zone : cmdEnum|panelID|loopNumber|deviceAddress|subAddress
            //
            // panelID for device disable/enable: VB6 forces 1 for SmartWatch-style
            // addressing (cases 108/109 in frmRSMNetworkManager.frm:1404/1419).
            // subAddress: always 0 for the disable/enable/zone verbs we handle today.
            //
            // Zone disable/enable: VB6 puts the zone number into panelID
            // (cases 110/111: iPanelID = iLoopNumber) with loop/device/sub = 0.
            string dataPacket = ((int)cmd).ToString();
            if (!withDeviceParams)
            {
                // Panel-wide (reset, silence, evacuate, mute): panelID 0 = every panel on
                // the module, loop/device/sub 0.  VB6 always sends the four fields (its
                // CmdQ.Add test commands and General Control 101/103/105/106); the bare
                // command number sent before this may not be accepted by the module.
                dataPacket += kSeparator + "0" + kSeparator + "0" + kSeparator + "0" + kSeparator + "0";
            }
            else
            {
                bool isZoneCmd = cmd == CmdToPanel.DisableZone || cmd == CmdToPanel.EnableZone;
                if (isZoneCmd)
                {
                    // zone number in panelID field; loop/device/subAddr all 0
                    dataPacket += kSeparator + zone + kSeparator + 0 + kSeparator + 0 + kSeparator + 0;
                }
                else
                {
                    // device disable/enable: panelID=1, then loop|device|subAddr=0
                    dataPacket += kSeparator + 1 + kSeparator + loop + kSeparator + device + kSeparator + 0;
                }
            }

            int messageID = NextMessageID();
            string body = "CMD" + kSeparator + messageID + kSeparator + targetModule + kSeparator
                          + (state.SerialNumber ?? "") + kSeparator + kSeparator + dataPacket;

            // Queued, then sent as soon as the module can take it (VB6 CmdQ.Add with
            // SendNow): a command for a module that is between connections waits for it
            // instead of being dropped.
            lock (state.WriteLock)
            {
                state.Commands.Add(new QueuedCommand
                {
                    MessageID = messageID,
                    Body = body,
                    Label = $"{cmd} ({dataPacket})",
                    Expiry = DateTime.Now.AddSeconds(kCommandExpirySeconds),
                });
            }
            this.NotifyClient($"SendCommand {cmd} -> {Label(state)} queued (msgID={messageID}, params='{dataPacket}'){(stream == null ? ", not connected yet" : "")}", false);
            SendNextCommand(state);
        }

        // VB6 clsCommandQueue.SendNextCommand: if nothing is in flight to this module,
        // send its oldest command; if no connection is open, ask the module to connect.
        private void SendNextCommand(ModuleState state)
        {
            var log = new List<string>();
            bool needAttention = false;
            lock (state.WriteLock)
            {
                DateTime now = DateTime.Now;
                for (int i = state.Commands.Count - 1; i >= 0; i--)
                {
                    var c = state.Commands[i];
                    if (c.Expiry > now) continue;
                    state.Commands.RemoveAt(i);
                    if (state.WaitingAckId == c.MessageID) state.WaitingAckId = 0;
                    log.Add($"Command {c.Label} to {Label(state)} dropped: not acknowledged within {kCommandExpirySeconds}s (sent {c.Sends} time(s))");
                }

                if (state.Commands.Count > 0)
                {
                    bool waiting = state.WaitingAckId != 0 && (now - state.SentAt).TotalSeconds < kAckTimeoutSeconds;
                    if (!waiting)
                    {
                        var next = state.Commands[0];
                        NetworkStream stream = state.Stream;
                        if (stream == null)
                        {
                            state.WaitingAckId = 0;
                            needAttention = true;
                        }
                        else
                        {
                            if (state.WaitingAckId == next.MessageID)
                                log.Add($"No reply to {next.Label} from {Label(state)} in {kAckTimeoutSeconds}s, sending again");
                            try
                            {
                                byte[] bytes = scrambleandencodemessage(next.Body);
                                stream.Write(bytes, 0, bytes.Length);
                                stream.Flush();
                                next.Sends++;
                                state.TXmessages++; // Status-page "Transmitted messages" counter
                                state.WaitingAckId = next.MessageID;
                                state.SentAt = now;
                                log.Add($"Sent {next.Label} to {Label(state)} (msgID={next.MessageID}, send {next.Sends})");
                            }
                            catch (Exception ex)
                            {
                                state.WaitingAckId = 0;
                                log.Add($"Send {next.Label} to {Label(state)} failed: {ex.Message}; kept for retry");
                            }
                        }
                    }
                }
            }
            foreach (var line in log) this.NotifyClient(line, false);
            if (needAttention) RequestAttention(state);
        }

        private void OnCommandReply(ModuleState state, int messageID, bool accepted)
        {
            string done = null;
            lock (state.WriteLock)
            {
                int i = state.Commands.FindIndex(c => c.MessageID == messageID);
                if (accepted && i >= 0)
                {
                    done = state.Commands[i].Label;
                    state.Commands.RemoveAt(i);
                }
                if (state.WaitingAckId == messageID || i < 0) state.WaitingAckId = 0;
            }
            if (done != null) this.NotifyClient($"{Label(state)} acknowledged {done} (msgID={messageID})", false);
            else if (!accepted) this.NotifyClient($"{Label(state)} refused msgID={messageID}; will retry", false);
            SendNextCommand(state);
        }

        // VB6 tmrCmdProcess_Timer: once a second, every module with work queued.
        private void ProcessCommandQueues()
        {
            if (Interlocked.Exchange(ref commandTimerBusy, 1) == 1) return;
            try
            {
                List<ModuleState> snapshot;
                lock (modulesLock) snapshot = new List<ModuleState>(modules.Values);
                foreach (var state in snapshot)
                {
                    bool work;
                    lock (state.WriteLock) work = state.Commands.Count > 0;
                    if (work) SendNextCommand(state);
                }
            }
            catch (Exception ex) { this.NotifyClient("RSM command queue: " + ex.Message, false); }
            finally { Interlocked.Exchange(ref commandTimerBusy, 0); }
        }

        // VB6 GetAttention: with no connection open to a module, connect to its request
        // port and send "???" (twice: the module doesn't acknowledge it).  The module
        // then opens its own connection to us, and the queued command goes on that.
        private void RequestAttention(ModuleState state)
        {
            string ip;
            int port;
            lock (state.WriteLock)
            {
                if ((DateTime.Now - state.AttentionAt).TotalSeconds < kAttentionGapSeconds) return;
                state.AttentionAt = DateTime.Now;
                ip = state.LastKnownIP;
                port = state.RequestPort > 0 ? state.RequestPort : kBasePort;
            }
            if (string.IsNullOrEmpty(ip) || ip == "0")
            {
                this.NotifyClient($"{Label(state)}: command waiting, but no address known to ask it to connect", false);
                return;
            }
            Task.Run(async () =>
            {
                try
                {
                    using (var client = new TcpClient())
                    {
                        var connect = client.ConnectAsync(ip, port);
                        if (await Task.WhenAny(connect, Task.Delay(3000)) != connect || !client.Connected)
                        {
                            this.NotifyClient($"Attention to {Label(state)} at {ip}:{port}: no answer", false);
                            return;
                        }
                        var stream = client.GetStream();
                        for (int i = 0; i < 2; i++)
                        {
                            string body = "???" + kSeparator + NextMessageID() + kSeparator + 0 + kSeparator + kSeparator + kSeparator + "???";
                            byte[] bytes = scrambleandencodemessage(body);
                            await stream.WriteAsync(bytes, 0, bytes.Length);
                            await stream.FlushAsync();
                        }
                        this.NotifyClient($"Attention sent to {Label(state)} at {ip}:{port}", false);
                    }
                }
                catch (Exception ex)
                {
                    this.NotifyClient($"Attention to {Label(state)} at {ip}:{port} failed: {ex.Message}", false);
                }
            });
        }

        // VB6 clsRSM.LoadRSMNode: the node files Data\*.rsm under the AMX folder hold
        // one section per node ([12]) with Use=1 for a node in use, plus its last known
        // address and request port.  Those nodes are watched from start-up, so one that
        // never talks raises a comms fail, and a command for one not yet connected can
        // ask it to connect.
        private void LoadConfiguredNodes()
        {
            string folder = Path.Combine(AmxFolders.Root(BaseFolder), "Data");
            int count = 0;
            try
            {
                if (!Directory.Exists(folder))
                {
                    this.NotifyClient($"PanelRSM: no node files ({folder} not found); nodes are watched once they first talk", false);
                    return;
                }
                foreach (string file in Directory.GetFiles(folder, "*.rsm"))
                {
                    foreach (var (node, keys) in ReadIniSections(file))
                    {
                        if (!int.TryParse(node, out int moduleNumber) || moduleNumber <= 0) continue;
                        if (!keys.TryGetValue("Use", out string use) || ParseInt(use) == 0) continue;
                        lock (modulesLock)
                        {
                            if (!modules.TryGetValue(moduleNumber, out ModuleState state))
                                modules[moduleNumber] = state = new ModuleState { ModuleNumber = moduleNumber };
                            state.Expected = true;
                            state.ExpectedSince = DateTime.Now;
                            if (keys.TryGetValue("LastKnownIP", out string ip) && ip != "0" && string.IsNullOrEmpty(state.LastKnownIP)) state.LastKnownIP = ip.Trim();
                            if (keys.TryGetValue("RP", out string rp) && state.RequestPort == 0) state.RequestPort = ParseInt(rp);
                            if (keys.TryGetValue("NodeName", out string name) && string.IsNullOrEmpty(state.FriendlyName)) state.FriendlyName = name.Trim();
                            if (keys.TryGetValue("Site", out string site) && string.IsNullOrEmpty(state.Site)) state.Site = site.Trim();
                        }
                        count++;
                    }
                }
                this.NotifyClient($"PanelRSM: {count} node(s) in use from {folder}", false);
            }
            catch (Exception ex)
            {
                this.NotifyClient($"PanelRSM: could not read the node files in {folder}: {ex.Message}", false);
            }
        }

        private static List<(string Section, Dictionary<string, string> Keys)> ReadIniSections(string file)
        {
            var result = new List<(string, Dictionary<string, string>)>();
            Dictionary<string, string> current = null;
            foreach (string raw in File.ReadAllLines(file, Encoding.Default))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith(";")) continue;
                if (line.StartsWith("[") && line.EndsWith("]"))
                {
                    current = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    result.Add((line.Substring(1, line.Length - 2).Trim(), current));
                    continue;
                }
                int eq = line.IndexOf('=');
                if (current != null && eq > 0) current[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
            }
            return result;
        }

        #endregion

        private void PassNWMDataToAMX1()
        {
            //Writes data about the NWM to AMX1's temporary data file
            //Uses the DDEchannel as identifier
            //This sub is unique to each Network Manager

            // Check file not already been updated
            if (File.Exists(CURRENTNWMDATAFILE))
            {
                List<List<string>> groups = new List<List<string>>();
                List<string> current = null;
                bool exists = false;
                foreach (var line in File.ReadAllLines(CURRENTNWMDATAFILE))
                {
                    if (line.Contains("RSM Network Manager") && current == null)
                        exists = true;
                }
                if (!exists)
                {
                    using (StreamWriter w = File.AppendText(CURRENTNWMDATAFILE))
                    {
                        // AssemblyFileVersion (1.0.0.N), not the pinned AssemblyVersion -
                        // this is the version AMX displays for the NWM.
                        string versionString = System.Reflection.CustomAttributeExtensions
                            .GetCustomAttribute<System.Reflection.AssemblyFileVersionAttribute>(
                                System.Reflection.Assembly.GetExecutingAssembly()).Version;

                        w.WriteLine("[0]\r\nProgName=RSM Network Manager");
                        w.WriteLine("Name=RSMNWM\r\nVersion=" + versionString + "\r\nNodeName=RSM Fire Panel");


                        w.WriteLine("Offset=0\r\nFirstNode=1\r\nLastNode=255");
                        w.WriteLine("Startup=" + DateTime.Now);

                        string exePath = Environment.ProcessPath!;
                        DateTime exeDate = File.GetLastWriteTime(exePath);
                        string exeDateTime = exeDate.ToString("dd/MM/yyyy HH:mm:ss");

                        w.WriteLine("1A=NWM DLL File Date\r\n1B=" + exeDateTime);
                        w.WriteLine("2A=\r\n2B=");
                        w.WriteLine("3A=\r\n3B=");
                        w.WriteLine("4A=\r\n4B=");
                        w.WriteLine("5A=\r\n5B=");
                        w.WriteLine("6A=\r\n6B=");
                        w.WriteLine("7A=\r\n7B=");
                        w.WriteLine("8A=\r\n8B=");
                        w.WriteLine("9A=\r\n9B=");
                        w.WriteLine("10A=\r\n10B=");
                        w.WriteLine("11A=\r\n11B=");
                        w.WriteLine("12A=\r\n12B=");
                        w.WriteLine("13A\r\n13B=");
                        w.WriteLine("14A=\r\n14B=");
                        w.WriteLine("15A=\r\n15B=\r\n16A=\r\n16B=\r\n17A=\r\n17B=\r\n18A=\r\n18B=\r\n19A=\r\n19B=\r\n20A=\r\n20B=\r\n21A=\r\n21B=\r\n22A=\r\n22B=\r\n23A=\r\n23B=\r\n24A=\r\n24B=\r\n25A=\r\n25B=\r\n");
                        w.Flush();
                    }
                }
            }
        }
    }
}
