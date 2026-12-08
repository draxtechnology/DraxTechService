#region usings
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Ports;
using System.Linq;
using System.Text;
using System.Threading;
#endregion

namespace DraxTechnology.Panels
{
    internal class PanelAdvanced : AbstractPanel
    {
        #region constants
        private const byte kackbyte = 0x06;
        private const byte kheartbeatdelayseconds = 5;
        private const byte kAdvancedStart = 254;
        private const byte kAdvancedEnd = 255;
        // Zone text store that AMX reads (legacy: App.Path + "\Temp\AdvZones.Txt").
        // Was a relative "Temp\AdvZones", which resolved against the process
        // working directory — console runs and the Windows service land in
        // different folders, so the file never reliably reached AMX1\Temp.
        private string AdvancedZoneTextFile => Path.Combine(BaseFolder, "Temp", "AdvZones");

        private const string adtUNKNOWNDEVICE = "Unknown Device";
        private const string adtAPOLLOIONISATION = "Ionisation Smoke";
        private const string adtAPOLLOOPTICAL = "Optical Smoke";
        private const string adtAPOLLOMULTISENSOR = "Multisensor";
        private const string adtAPOLLOHEAT = "Heat";
        private const string adtZONEMONITOR = "Zone Monitor";
        private const string adtCALLPOINT = "Call point";
        private const string adtTEMPERATURESENSOR = "Temperature Sensor";
        private const string adtVOLTS1 = "Volts";
        private const string adtVOLTS2 = "Volts";
        private const string adtVOLTS3 = "Volts";
        private const string adtSWITCH = "Switch";
        private const string adtSOUNDER = "Sounder";
        private const string adtMONITOREDRELAY = "Monitored Relay";
        private const string adtRELAY = "Relay";
        private const string adtMONITOR = "Monitor";
        private const string adtCURRENT = "Current";
        private const string adtCURRENT2 = "Current";
        private const string adtCO_FIRE = "Carbon Monoxide - Fire";
        private const string adtCO_GASSENSOR = "Carbon Monoxide - Gas Sensor";
        private const string adtFLAMEDETECTOR = "Flame Detector";
        private const string adtSWITCH_MONITORED = "Switch (Monitored)";
        private const string adtHOCHIKIIONISATION = "Ionisation Smoke";
        private const string adtHOCHIKIOPTICAL = "Optical Smoke";
        private const string adtHOCHIKIMULTISENSOR = "Multisensor";
        private const string adtHOCHIKIHEAT = "Heat";
        private const string adtDOUBLEADDRESS = "Double Address";
        private const string adtBEACON = "Beacon";
        private const string adtMULTIHEAT = "Multisensor Heat";
        private const string adtRATEOFRISEHEAT = "Rate of Rise Heat";
        private const string adtOPTICALSMOKE = "Optical Smoke";
        private const string adtFLAME = "Flame";
        private const string adtINPUT1 = "Input";
        private const string adtINPUT2 = "Input";
        #endregion

        #region private variables
        private bool AcknowledgeMessage = false;
        private byte lastprocessedsequence = 255;
        private int AdvancedDestinationAddress = 0;
        private int AdvancedSourceAddress = 0;
        private int ControlPacketSequence = 0;
        private int giNWMDefaultZoneText = 0;
        private int giIgnoreNullZoneText = 0;
        private int giNWMRefreshZonesConfig = 0;
        private byte HBT_Panel1 = 0;
        private bool gbUseSubAddressOffset = false;
        private int giSubAddressOffset = 0;
        private int UseClassicIsolations = 0;
        private int giDisableHasPriority = 0;
        int p1 = 0;
        int p2 = 0;
        int p3 = 0;
        int p4 = 0;
        int evnum = 0;
        string message2 = "";
        #endregion

        #region constructors
        public PanelAdvanced(string baselogfolder, string identifier) : base(baselogfolder, identifier, "AdvMan", "ADV")
        {
            if (!String.IsNullOrEmpty(identifier))
            {
                // The Advanced is polled: the VB sent its poll every second and
                // events ride on the exchange. The shared 60s heartbeat left
                // minute-long windows where the panel had no conversation to
                // deliver events into — use the Advanced-local 5s cadence.
                heartbeat_timer = new Timer(heartbeat_timer_callback, this.Identifier, 500, kheartbeatdelayseconds * 1000);
                this.Offset = base.GetSetting<int>(ksettingsetupsection, "Amx1Offset");
                InitAnalogueStore();
            }
        }
        #endregion

        #region public methods
        public override string FakeString
        {
            get
            {
                byte[] readbhyte = new byte[]
                {
                        254, 128, 0, 0, 26, 10, 19, 1, 1, 1, 0, 1, 0, 1, 4, 2, 83, 77, 79, 75, 69, 32, 49, 0,
                        10, 12, 1, 1, 3, 0, 1, 0, 1, 4, 2, 0, 10, 12, 1, 1, 4, 0, 1, 0, 1, 4, 6, 0,
                        10, 12, 1, 1, 5, 0, 1, 0, 1, 4, 21, 0, 10, 12, 1, 1, 6, 0, 1, 0, 1, 4, 11, 0,
                        240, 73, 214, 255, 254, 128, 0, 0, 26, 10, 19, 1, 1, 1, 0, 1, 0, 1, 4, 2, 83, 77, 79, 75,
                        69, 32, 49, 0, 10, 12, 1, 1, 3, 0, 1, 0, 1, 4, 2, 0, 10, 12, 1, 1, 4, 0, 1, 0,
                        1, 4, 6, 0, 10, 12, 1, 1, 5, 0, 1, 0, 1, 4, 21, 0, 10, 12, 1, 1, 6, 0, 1, 0,
                        1, 4, 11, 0, 240, 73, 214, 255
                };
                return Encoding.Default.GetString(readbhyte);
            }
        }
        public override string PanelVersion => "1.0.0.0";

        public override void SerialPort_Datareceived(object sender, SerialDataReceivedEventArgs e)
        {
            lastDataReceived = DateTime.Now;
            NoteHalfDuplexReceive(false);

            // Bounded poll-until-stable instead of the base handler's fixed
            // 1-second sleep: at 38400 a frame lands in milliseconds, and that
            // fixed wait was the main cost of the ~3s-per-device scan seen live
            // (2026-07-16). Proceed once the buffer has stopped growing for two
            // consecutive 25ms samples, capped at 500ms.
            // Read guard like the base handler: a removed USB adaptor kills
            // the handle mid-event and BytesToRead/Read throw on the
            // SerialPort event thread — unhandled there, that takes the whole
            // service down (this override never had the base's guard).
            byte[] readbytes;
            try
            {
                int lastcount = -1, stable = 0;
                for (int i = 0; i < 20 && stable < 2; i++)
                {
                    int now = serialport.BytesToRead;
                    if (now == lastcount) stable++;
                    else { stable = 0; lastcount = now; }
                    Thread.Sleep(25);
                }

                int bytestoread = serialport.BytesToRead;
                if (bytestoread == 0) return;

                readbytes = new byte[bytestoread];
                int numberread = serialport.Read(readbytes, 0, bytestoread);
                if (numberread == 0) return;
            }
            catch (Exception ex)
            {
                this.NotifyClient("Serial read failed (adaptor removed?): " + ex.Message, false);
                try { serialport.Close(); } catch { }
                return;
            }

            lock (parseLock)
            {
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

        public override void Parse(byte[] buffer)
        {
            base.Parse(buffer);

            // Raw dump of everything off the wire while the analogue response
            // format is unconfirmed — the chunker below silently drops bytes
            // outside 254…255 frames, and the reply may not use that framing.
            base.NotifyClient("Serial RX (" + buffer.Length + " bytes): " + string.Join(", ", buffer), false);

            int removebytes = 0;
            List<byte[]> chunks = Elements.Chunker(buffer, 254, 255, out removebytes);

            if (chunks.Count == 0)
            {
                return;
            }


            foreach (var chunk in chunks)
            {
                processmessage(chunk);
            }

            this.buffer.Clear();
        }

        public override void StartUp(int fakemode)
        {
            int settingbaudrate = base.GetSetting<int>(ksettingsetupsection, "BaudRate");
            string settingparity = base.GetSetting<string>(ksettingsetupsection, "Parity");
            int settingdatabits = base.GetSetting<int>(ksettingsetupsection, "DataBits");
            int settingstopbits = base.GetSetting<int>(ksettingsetupsection, "StopBits");
            int giNMWRefreshZonesStart = base.GetSetting<int>(ksettingsetupsection, "RefreshZonesStart");
            giNWMDefaultZoneText = base.GetSetting<int>(ksettingsetupsection, "DefaultZoneText");
            giIgnoreNullZoneText = base.GetSetting<int>(ksettingsetupsection, "IgnoreNullZoneText");
            giNWMRefreshZonesConfig = base.GetSetting<int>(ksettingsetupsection, "RefreshZonesConfig");
            HBT_Panel1 = base.GetSetting<byte>(ksettingpanelsection + "1", "hb");
            gbUseSubAddressOffset = base.GetSetting<bool>(ksettingsetupsection, "UseSubAddressOffset");
            giSubAddressOffset = base.GetSetting<int>(ksettingsetupsection, "SubAddressOffset");
            UseClassicIsolations = base.GetSetting<int>(ksettingsetupsection, "UseClassicIsolations");
            giDisableHasPriority = base.GetSetting<int>(ksettingsetupsection, "DisablePriority");

            string x = GetZoneText(1.ToString());
            if (fakemode > 0)
            {
                return;
            }

            // we are a real serial port 
            serialport = new SerialPort(this.Identifier);
            serialport.BaudRate = settingbaudrate;

            Parity parity = Parity.None;
            string friendlyparity = settingparity.Substring(0, 1).ToUpper();
            if (friendlyparity == "E")
                parity = Parity.Even;
            if (friendlyparity == "O")
                parity = Parity.Odd;

            serialport.Parity = parity;

            serialport.DataBits = settingdatabits;
            serialport.StopBits = (StopBits)settingstopbits;
            serialport.Handshake = Handshake.None;
            serialport.DataReceived += SerialPort_Datareceived;
            if (serialport.IsOpen)
            {
                serialport.Close();
            }
            base.NotifyClient("Attempting Open " + serialport.PortName, false);
            serialport.Encoding = System.Text.Encoding.ASCII;
            serialport.DtrEnable = true;

            serialport.ReadBufferSize = 14000;
            serialport.WriteBufferSize = 5000;

            serialport.ReadTimeout = 500;
            serialport.ParityReplace = (byte)0;
            serialport.ReceivedBytesThreshold = 1;
            try
            {
                serialport.Open();
            }
            catch (Exception)
            {
                base.NotifyClient("Failed To Open " + serialport.PortName, false);
            }

            if (serialport.IsOpen)
            {
                serialport.DiscardInBuffer();
                serialport.DiscardOutBuffer();

                Byte[] start = new Byte[] { 40, 4, 1, 0 };
                Byte[] startnew = definecontrol(start);
                serialsend(startnew);

                if (giNMWRefreshZonesStart == 1)
                {
                    base.NotifyClient("Startup - initialising zone text requests", false);
                    Byte[] start1 = new Byte[] { 41, 0, 0, 0, 0, 0, 1, 1 };
                    Byte[] startnew1 = definecontrol(start1);
                    serialsend(startnew1);
                }
                else
                {
                    base.NotifyClient("Startup - zone text requests not required", false);
                }
            }
        }

        public override void Evacuate(string passedvalues)
        {
            Byte[] evac = new Byte[] { 61, 0, 1, 0, 0, 0, 0 };

            Byte[] evacnew = definecontrol(evac);

            // Byte[] evactest = new Byte[] { kAdvancedStart, 128, 0, 0, 4, 61, 7, 1, 0, 0, 0, 0, 240, 225, 100, kAdvancedEnd };

            serialsend(evacnew);

            p1 = 15; p2 = 1;
            p3 = 0; p4 = 70;

            p2 = p2 + this.Offset;
            message2 = "Evacuate";

            evnum = CSAMXSingleton.CS.MakeInputNumber(p2, p3, p4, p1);
            send_response_amx(evnum, "", message2);
        }
        public override void EvacuateNetwork(string passedvalues)
        {
            Console.WriteLine(DateTime.Now + ": " + "GOT EVACUATE NETWORK PLEASE SEND TO SERIAL PORT TO SILENCE ALARM");
        }
        public override void Silence(string passedvalues)
        {
            Byte[] silence = new Byte[] { 60, 0, 32, 0, 0, 0 };

            Byte[] silencenew = definecontrol(silence);

            serialsend(silencenew);

            p1 = 15; p2 = 1;
            p3 = 0; p4 = 70;

            p2 = p2 + this.Offset;
            message2 = "Alarms Silenced";

            evnum = CSAMXSingleton.CS.MakeInputNumber(p2, p3, p4, p1);
            send_response_amx(evnum, "", message2);
        }

        public override void Alert(string passedvalues)
        {
            Byte[] alert = new Byte[] { 61, 0, 2, 0, 0, 0, 0 };

            Byte[] alertnew = definecontrol(alert);

            serialsend(alertnew);

            p1 = 15; p2 = 1;
            p3 = 0; p4 = 70;

            p2 = p2 + this.Offset;
            message2 = "Alert";

            evnum = CSAMXSingleton.CS.MakeInputNumber(p2, p3, p4, p1);
            send_response_amx(evnum, "", message2);
        }

        // Mute Buzzer: control 60 with 4 where Silence has 32 (Phil Spooner's
        // frmADVNetworkManager.frm, Case 106 / Case 16).  It only logged before,
        // so Mute did nothing on an Advanced panel (Mike, 2026-12-08).
        public override void MuteBuzzers(string passedvalues)
        {
            Byte[] mute = new Byte[] { 60, 0, 4, 0, 0, 0 };
            serialsend(definecontrol(mute));
        }

        public override void Reset(string passedvalues)
        {
            Byte[] reset = new Byte[] { 60, 0, 2, 0, 0, 0 };

            Byte[] resetnew = definecontrol(reset);

            serialsend(resetnew);

            p1 = 15; p2 = 1;
            p3 = 0; p4 = 70;

            p2 = p2 + this.Offset;
            message2 = "Alarms Reset";

            evnum = CSAMXSingleton.CS.MakeInputNumber(p2, p3, p4, p1);
            send_response_amx(evnum, "", message2);
        }
        public override void DisableDevice(string passedvalues)
        {
            ParsePassedValues(passedvalues, out int node, out int loop, out int zone, out int device);

            // Field order from the production VB (frmADVNetworkManager.frm:1256):
            // command 70, len, 0x85, PANEL, ZONE, input, input type, on.
            // Previously the panel was hardcoded to 1 and the node sat in the
            // zone slot, so any device outside zone==node was politely ignored.
            Byte[] devicedisable = new Byte[] { 70, 0, 0x85, (byte)node, (byte)zone, (byte)device, 0, 1 };

            Byte[] devicedisablenew = definecontrol(devicedisable);

            serialsend(devicedisablenew);

            int inputtype = 4;
            string text = "";
            bool on = true;

            node = node + this.Offset;
            evnum = CSAMXSingleton.CS.MakeInputNumber(node, loop, device, inputtype);
            send_response_amx_disable(evnum, "", message2, text, on);
            SendEvent("Advanced", NwmData.IsolationToAmx, inputtype, text, on, node, loop, device);

        }
        public override void EnableDevice(string passedvalues)
        {
            ParsePassedValues(passedvalues, out int node, out int loop, out int zone, out int device);

            // Same field order as DisableDevice: panel, zone, input, input type, off.
            Byte[] enabledevice = new Byte[] { 70, 0, 0x85, (byte)node, (byte)zone, (byte)device, 0, 0 };

            Byte[] enabledevicenew = definecontrol(enabledevice);

            serialsend(enabledevicenew);

            int inputtype = 4;
            string text = "";
            bool on = false;

            node = node + this.Offset;
            evnum = CSAMXSingleton.CS.MakeInputNumber(node, loop, device, inputtype, on);
            send_response_amx_disable(evnum, "", message2, text, on);
            SendEvent("Advanced", NwmData.IsolationToAmx, inputtype, text, on, node, loop, device);
        }

        public override void DisableZone(string passedvalues)
        {
            ParsePassedValues(passedvalues, out int node, out int loop, out int zone, out int device);

            byte lowByte = (byte)(zone % 256);
            byte highByte = (byte)(zone / 256);

            Byte[] disablezone = new Byte[] { 70, 0, 0x83, lowByte, highByte, 0, 0, 1 };

            Byte[] disablezonenew = definecontrol(disablezone);

            serialsend(disablezonenew);

            int inputtype = 15;
            string text = "";
            bool on = true;

            node = node + this.Offset;
            SendEvent("Advanced", NwmData.IsolationToAmx, inputtype, text, on, node, loop, device);
        }
        public override void EnableZone(string passedvalues)
        {
            ParsePassedValues(passedvalues, out int node, out int loop, out int zone, out int device);

            byte lowByte = (byte)(zone % 256);
            byte highByte = (byte)(zone / 256);

            Byte[] enablezone = new Byte[] { 70, 0, 0x83, lowByte, highByte, 0, 0, 0 };

            Byte[] enablezonenew = definecontrol(enablezone);

            serialsend(enablezonenew);

            int inputtype = 15;
            string text = "";
            bool on = false;

            node = node + this.Offset;
            SendEvent("Advanced", NwmData.IsolationToAmx, inputtype, text, on, node, loop, device);
        }
        public override void Analogue(string passedvalues)
        {
            ParsePassedValues(passedvalues, out int node, out int loop, out int zone, out int device);

            // Request side from Phil Spooner's ADVNetManager.bas (GetLoopAnalogValues /
            // the DEVANALOGREQ handler): command 43 asks a device for its analogue
            // value. The legacy source carries no response decode, so the reply
            // format is unconfirmed on a live panel — the raw RX dump in Parse
            // captures whatever comes back, same approach that cracked the Syncro.
            Byte[] analogue = new Byte[] { 43, 0, (byte)node, (byte)loop, (byte)device, 0 };

            Byte[] analoguenew = definecontrol(analogue);

            base.NotifyClient("Send Analogue to Advanced Node " + node + " Loop " + loop + " Device " + device, false);
            serialsend(analoguenew);
        }
        #endregion

        #region private methods
        private byte[] definecontrol(byte[] evac)
        {
            // Convert input into a mutable list for easier manipulation
            List<byte> controlBytes = new List<byte>(evac);

            if (controlBytes.Count >= 2)
            {
                controlBytes[1] = (byte)controlBytes.Count;
            }

            // Add 0xF0 if not acknowledging
            if (!AcknowledgeMessage)
            {
                controlBytes.Add(0xF0);
            }

            // Prepend 4 header bytes: Start (0x80), Destination, Source, Sequence
            List<byte> header = new List<byte>
            {
                0x80,                          // Start marker
                (byte)AdvancedDestinationAddress,   // Destination
                (byte)AdvancedSourceAddress         // Source
            };

            // Set sequence number
            if (AcknowledgeMessage)
            {
                header.Add(0x00);
            }
            else
            {
                ControlPacketSequence++;
                if (ControlPacketSequence > 200)
                    ControlPacketSequence = 1;

                header.Add((byte)ControlPacketSequence);
            }

            // Combine header and control bytes
            List<byte> fullPacket = new List<byte>();
            fullPacket.AddRange(header);
            fullPacket.AddRange(controlBytes);

            // Do CRC and adjust for clash characters
            byte[] processed = doadvancedcrccalculation(fullPacket.ToArray());
            processed = MakeControlClashCharacters(processed);

            // Wrap with SOM (0xFE) and EOM (0xFF)
            List<byte> finalPacket = new List<byte>
            {
                0xFE
            };
            finalPacket.AddRange(processed);
            finalPacket.Add(0xFF);

            return finalPacket.ToArray();
        }
        private bool processmessage(byte[] ourmessage)
        {
            string hex = BitConverter.ToString(ourmessage);
            this.NotifyClient("Received (Hex): " + hex, false);
            string numeric = string.Join(" ", ourmessage.Select(b => b.ToString()));
            this.NotifyClient("Received (Numeric): " + numeric, false);


            string strmsg = Encoding.UTF8.GetString(ourmessage, 0, ourmessage.Length - 1);

            if (ourmessage.Length >= 6 &&
                ourmessage[1] == 128 && ourmessage[2] == 0 &&
                ourmessage[3] == 0 && ourmessage[4] == 0 &&
                ourmessage[5] == 1)
            {
                return true; // skip this specific pattern
            }


            // The panel re-sends a sequenced packet every second until acked;
            // the VB skipped consecutive repeats ("Repeated packet with same
            // seq"). Re-ack but do not re-process, or a re-sent analogue or
            // event packet lands twice (duplicate rows seen live 2026-07-16).
            byte incomingseq = ourmessage.Length > 3 ? ourmessage[3] : (byte)0;
            if (incomingseq != 0 && incomingseq == lastprocessedsequence)
            {
                AcknowledgeMessage = true;
                Byte[] repeatack = definecontrol(new Byte[] { 1, 0, incomingseq, 1 });
                serialsend(repeatack);
                AcknowledgeMessage = false;
                return true;
            }
            if (incomingseq != 0) lastprocessedsequence = incomingseq;

            int removebytes = 0;

            List<byte[]> chunks = advancedchunker(1, ourmessage.Skip(3).ToArray(), 240, out removebytes);

            foreach (var chunk in chunks)
            {
                // Chunks shorter than any real packet are the CRC bytes left
                // over after the 240 terminator — the source of the "Unknown
                // Command" log noise (2026-07-16). Nothing to process or ack.
                if (chunk.Length < 3) continue;

                int node = 0;
                int loopnumber = 0;
                int deviceaddress = 0;
                int devicesubaddress = 0;
                int zone = 0;
                int inputtype = 13;
                int evnum1 = 0;
                bool on = true;

                switch (chunk[0])
                {
                    case 1:  // Acknowledgement

                        Console.WriteLine(DateTime.Now + ": " + "Acknowledgement");
                        break;

                    case 10:   // Device Status

                        Console.WriteLine(DateTime.Now + ": " + "Device Status");
                        node = (int)chunk[2];
                        loopnumber = (int)chunk[3];
                        deviceaddress = (int)chunk[4];
                        devicesubaddress = (int)chunk[5];
                        zone = (int)chunk[6];
                        int devicestate = (int)chunk[8];
                        string devicetype = getadvanceddevicetype((int)chunk[10]);
                        string devicetext = string.Empty;
                        int iNodeOffset = this.Offset;
                        string devicetypetext = string.Empty;

                        for (int i = 11; i < 12 + 12 && i < chunk.Length; i++)
                        {
                            devicetext += (char)chunk[i];
                        }

                        Console.WriteLine(DateTime.Now + ": " + strmsg);

                        // Return-to-normal trigger: Reset always clears; a Normal
                        // report clears unless the disabled bit is still set and
                        // DisablePriority isn't overriding it (ADVNetManager.bas
                        // ~2676, ~4559 — DeviceState arbitrated against the
                        // disabled bit via DisablePriority, not just chunk[9]==0).
                        bool disabledBit = ((int)chunk[9] & 4) != 0;
                        bool returnToNormal = devicestate == 28
                            || (devicestate == 1 && (giDisableHasPriority != 0 || !disabledBit));

                        if (returnToNormal)
                        {
                            inputtype = 4;
                            on = false;
                            if (!TryApplySubAddressInputType(devicesubaddress, devicetype, ref iNodeOffset, ref inputtype))
                            {
                                if (gbUseSubAddressOffset && ElementsExtensions.In(devicetype, "Switch", "Relay", "Zone Monitor"))
                                {
                                    iNodeOffset = giSubAddressOffset;
                                }
                            }
                        }
                        else if (disabledBit)   // Device Disabled
                        {
                            this.NotifyClient("Device Disabled", false);
                            this.NotifyClient("Device Type: " + devicetype, false);
                            inputtype = 4;
                            on = true;

                            if (devicetype == "Zone Monitor")
                            {
                                if (loopnumber == 0)
                                {
                                    loopnumber = 1;
                                }
                            }

                            if (TryApplySubAddressInputType(devicesubaddress, devicetype, ref iNodeOffset, ref inputtype))
                            {
                                this.NotifyClient("************* Disable Module ************ " + devicetype + " - Sub Address : " + devicesubaddress, false);
                                devicetypetext = devicetype + " " + deviceaddress + "." + devicesubaddress + " Disabled";
                            }
                            else if (UseClassicIsolations != 0)
                            {
                                this.NotifyClient("*** Use Classic Isolations ***", false);
                            }
                        }

                        switch (chunk[8])
                        {
                            case 3:   // Device Missing
                                this.NotifyClient("Device Missing", false);
                                inputtype = 8;
                                on = true;
                                devicetext = devicetype + " Device Missing";
                                break;

                            case 25:  // Silence
                                inputtype = 15;
                                on = true;
                                deviceaddress = 61;
                                devicetext = "Silence Key";
                                break;

                            case 26:  // Resound
                                inputtype = 15;
                                on = true;
                                deviceaddress = 63;
                                devicetext = "Resound Key";
                                break;

                            case 27:  // Mute
                                inputtype = 15;
                                on = true;
                                deviceaddress = 60;
                                devicetext = "Mute Key";
                                break;

                            case 28:  // Reset
                                inputtype = 15;
                                on = true;
                                deviceaddress = 59;
                                devicetext = "Reset Key";
                                break;

                            case 30:  // Pre Alarm
                                inputtype = 15;
                                on = true;
                                deviceaddress = 59;
                                devicetext = "Pre Alarm Key";
                                break;

                            case 31:  // Security Alert
                                inputtype = 15;
                                on = true;
                                deviceaddress = 59;
                                devicetext = "Security Alert";
                                break;

                            case 32:   // Evacuate
                                inputtype = 15;
                                on = true;
                                deviceaddress = 62;
                                devicetext = "Evacuate Key";
                                break;

                            case 33:   // Fire Alarm
                                inputtype = 0;
                                on = true;
                                break;

                            case 34:   // Fire Test
                                inputtype = 0;
                                on = true;
                                break;
                        }
                        evnum1 = CSAMXSingleton.CS.MakeInputNumber(node + iNodeOffset, loopnumber, deviceaddress, inputtype, on);
                        string message1 = devicetext;

                        CSAMXSingleton.CS.SendAlarmToAMX(evnum1, GetZoneText(zone.ToString()), message1, devicetypetext);
                        CSAMXSingleton.CS.FlushMessages();
                        break;

                    case 11:  // Node Status

                        this.NotifyClient("Node Status", false);
                        break;

                    case 12:   // Network Configuration Change

                        this.NotifyClient("Zone Text Rrefesh", false);

                        string zonetext_refresh = string.Empty;
                        for (int i = 4; i < 35 && i < chunk.Length; i++)
                        {
                            if ((char)chunk[i] == '\0')  // Chr(0)
                                break;

                            zonetext_refresh += (char)chunk[i];
                        }
                        zone = (int)chunk[2];

                        if (zonetext_refresh.Length > 0 || giNWMRefreshZonesConfig == 0)
                        {
                            SettingsSingletonCustom.Filename(AdvancedZoneTextFile).SetSetting("Zones", zone.ToString(), zone + " - " + zonetext_refresh);
                            SettingsSingletonCustom.Filename(AdvancedZoneTextFile).SaveSettings();
                            //WriteToIniFile("Zones", zone.ToString(), zone + " - " + zonetext_refresh, AdvancedZoneTextFile);
                        }
                        break;

                    case 13:   // Zone Text 

                        this.NotifyClient("Zone Text", false);

                        string zonetext = string.Empty;
                        for (int i = 4; i < 35 && i < chunk.Length; i++)
                        {
                            if ((char)chunk[i] == '\0')  // Chr(0)
                                break;

                            zonetext += (char)chunk[i];
                        }
                        zone = (int)chunk[2];

                        if (zonetext.Length > 0 || giIgnoreNullZoneText == 0)
                        {
                            SettingsSingletonCustom.Filename(AdvancedZoneTextFile).SetSetting("Zones", zone.ToString(), zone + " - " + zonetext);
                            SettingsSingletonCustom.Filename(AdvancedZoneTextFile).SaveSettings();
                            //WriteToIniFile("Zones", zone.ToString(), zone + " - " + zonetext, AdvancedZoneTextFile);
                        }
                        break;

                    case 14:   // Analogue Value (response to the command 43 request)

                        // Live frame, 2026-07-16: chunk = [14, len, panel, loop,
                        // address, subaddress, valueLen, ASCII value…, 0] — the
                        // value arrives as text ("16" for the call point, the
                        // Apollo normal).
                        string DeviceAnalogueValue = "";

                        for (int n = 0; n <= 7 && 7 + n < chunk.Length; n++)
                        {
                            char c = (char)chunk[7 + n];
                            if (c == '\0')  // Chr(0)
                                break;

                            DeviceAnalogueValue += c;
                        }

                        int analoguenode = chunk.Length > 4 ? chunk[2] : 0;
                        int analogueloop = chunk.Length > 4 ? chunk[3] : 0;
                        int analogueaddress = chunk.Length > 4 ? chunk[4] : 0;

                        base.NotifyClient("Analogue Node Received: " + analoguenode, false);
                        base.NotifyClient("Analogue Address Received: " + analogueaddress, false);
                        base.NotifyClient("Analogue Value Received: " + DeviceAnalogueValue, false);

                        // The text can carry a mode suffix ("23 M3" = value 23,
                        // mode 3, seen live on the optical) — store the leading
                        // number; the log line above keeps the full text.
                        string leadingdigits = new string(DeviceAnalogueValue.Trim().TakeWhile(char.IsDigit).ToArray());
                        if (int.TryParse(leadingdigits, out int analoguevalue))
                        {
                            addtoanalogue("Advanced",analoguenode, analogueloop, analogueaddress.ToString(), analoguevalue);
                        }
                        break;

                    case 15:   // Output Activated by BMS 

                        Console.WriteLine(DateTime.Now + ": " + "BMS");
                        node = (int)chunk[2];
                        loopnumber = (int)chunk[3];
                        deviceaddress = (int)chunk[4];
                        devicesubaddress = (int)chunk[5];

                        if ((int)chunk[6] == 1)
                        {
                            evnum1 = CSAMXSingleton.CS.MakeInputNumber(node + this.Offset, loopnumber, deviceaddress, inputtype);
                            CSAMXSingleton.CS.SendAlarmToAMX(evnum1, "", "", "");
                            CSAMXSingleton.CS.FlushMessages();
                        }
                        else
                        {
                            evnum1 = CSAMXSingleton.CS.MakeInputNumber(node + this.Offset, loopnumber, deviceaddress, inputtype, false);
                            CSAMXSingleton.CS.SendAlarmToAMX(evnum1, "", "", "");
                            CSAMXSingleton.CS.FlushMessages();
                        }
                        break;

                    default:
                        Console.WriteLine(DateTime.Now + ": " + "Unknown Command: " + chunk[0]);
                        this.NotifyClient("Unknown Command: " + chunk[0], false);

                        return false;
                }

                // Echo the incoming packet's sequence number (frame is
                // [0x80, dest, src, SEQ, …]; VB clsAdvancedControl writes it at
                // position 4). This previously echoed ourmessage[0] — the 0x80
                // start marker — so every ack said sequence 128, the panel never
                // considered its packets delivered, and its event queue never
                // advanced: events reached the VB but not us (2026-07-16).
                byte packetsequence = ourmessage.Length > 3 ? ourmessage[3] : (byte)0;

                // send acknowledge
                AcknowledgeMessage = true;
                Byte[] stracknowledge = new Byte[] { 1, 0, packetsequence, 1 };
                Byte[] stracknowledgenew = definecontrol(stracknowledge);
                serialsend(stracknowledgenew);
                AcknowledgeMessage = false;

                string result = BitConverter.ToString(stracknowledge);
                this.NotifyClient("Sent " + result, false);
            }
            return true;
        }

        // SA1..SA7 each get one dedicated "Disable SAn" AMX input, InputType =
        // 2n-1 (ADVNetManager.bas:1542 legend). Sounder/Beacon and Classic
        // Isolations use their own separate handling and are excluded here.
        private bool TryApplySubAddressInputType(int devicesubaddress, string devicetype, ref int iNodeOffset, ref int inputtype)
        {
            if (!gbUseSubAddressOffset || UseClassicIsolations != 0) return false;
            if (devicesubaddress < 1 || devicesubaddress > 7) return false;
            if (ElementsExtensions.In(devicetype, "Sounder", "Beacon")) return false;

            iNodeOffset = giSubAddressOffset;
            inputtype = (2 * devicesubaddress) - 1;
            return true;
        }

        private string getadvanceddevicetype(int deviceType)
        {
            switch (deviceType)
            {
                case 0: return adtUNKNOWNDEVICE;
                case 1: return adtAPOLLOIONISATION;
                case 2: return adtAPOLLOOPTICAL;
                case 3: return adtAPOLLOMULTISENSOR;
                case 4: return adtAPOLLOHEAT;
                case 5: return adtZONEMONITOR;
                case 6: return adtCALLPOINT;
                case 7: return adtTEMPERATURESENSOR;
                case 8: return adtVOLTS1;
                case 9: return adtVOLTS2;
                case 10: return adtVOLTS3;
                case 11: return adtSWITCH;
                case 12: return adtSOUNDER;
                case 13: return adtMONITOREDRELAY;
                case 14: return adtRELAY;
                case 15: return adtMONITOR;
                case 16: return adtCURRENT;
                case 17: return adtCURRENT;
                case 18: return adtCO_FIRE;
                case 19: return adtCO_GASSENSOR;
                case 20: return adtFLAMEDETECTOR;
                case 21: return adtSWITCH_MONITORED;
                case 22: return adtHOCHIKIIONISATION;
                case 23: return adtHOCHIKIOPTICAL;
                case 24: return adtHOCHIKIMULTISENSOR;
                case 25: return adtHOCHIKIHEAT;
                case 26: return adtDOUBLEADDRESS;
                case 27: return adtBEACON;
                case 28: return adtMULTIHEAT;
                case 29: return adtRATEOFRISEHEAT;
                case 30: return adtOPTICALSMOKE;
                case 31: return adtFLAME;
                case 32: return adtINPUT1;
                case 33: return adtINPUT2;
                default: return string.Empty;        // unknown / unsupported
            }
        }

        protected override void heartbeat_timer_callback(object sender)
        {
            Console.WriteLine(DateTime.Now + ": " + "Sent Heartbeat");

            Byte[] heartbeat = new Byte[] { 42, 0, HBT_Panel1 };

            Byte[] heartbeatnew = definecontrol(heartbeat);
            serialsend(heartbeatnew);
        }

        private byte[] doadvancedcrccalculation(byte[] message)
        {
            // Append two spaces (0x20) for CRC storage
            byte[] extended = new byte[message.Length + 2];
            Array.Copy(message, extended, message.Length);
            extended[extended.Length - 2] = 0x20;
            extended[extended.Length - 1] = 0x20;

            // Call external CRC function - assumes it modifies `extended` in-place
            bool success = advancedcrccalculate(extended, extended.Length);

            if (!success)
            {
                return Array.Empty<byte>();
            }

            return extended;
        }

        private bool advancedcrccalculate(byte[] data, int length)
        {
            if (length < 2) return false;

            ushort crc = 0xFFFF;

            for (int i = 0; i < length - 2; i++) // skip last 2 bytes
            {
                crc ^= (ushort)(data[i]);
                for (int j = 0; j < 8; j++)
                {
                    if ((crc & 1) != 0)
                        crc = (ushort)((crc >> 1) ^ 0xA001);
                    else
                        crc >>= 1;
                }
            }

            // Place CRC in last two bytes (little-endian)
            data[length - 2] = (byte)(crc & 0xFF);        // Low byte
            data[length - 1] = (byte)((crc >> 8) & 0xFF); // High byte

            return true;
        }
        private byte[] MakeControlClashCharacters(byte[] message)
        {
            List<byte> result = new List<byte>();

            foreach (byte b in message)
            {
                if (b < 0xFA)
                {
                    result.Add(b);
                }
                else
                {
                    result.Add(0xFA);
                    result.Add((byte)(b - 0xFA));
                }
            }

            return result.ToArray();
        }

        // Advanced chunker to handle length-prefixed chunks with end byte
        private List<byte[]> advancedchunker(int lengthofchar, byte[] data, byte end, out int removelength)
        {
            List<byte[]> chunks = new List<byte[]>();
            int startpos = 1;
            removelength = 0;

            while (true)
            {
                if (startpos + lengthofchar >= data.Length)
                {
                    break;
                }

                byte workingcommand = data[startpos];
                if (workingcommand == end)
                {
                    break;
                }

                byte chunklength = data[startpos + lengthofchar];
                if (chunklength == 0)
                {
                    // A zero-length chunk can't advance startpos — one corrupt
                    // length byte would spin this loop forever on the receive thread.
                    break;
                }
                byte[] chunk = data.Skip(startpos).Take(chunklength).ToArray();
                chunks.Add(chunk);
                removelength += chunk.Length;
                // move to end pos
                startpos += chunk.Length;
            }

            return chunks;
        }
        private string GetZoneText(string zone)
        {
            string result;
            string sDefText = "";
            if (giNWMDefaultZoneText != 0)
            {
                sDefText = $"Zone {zone}";
            }

            try
            {
                result = SettingsSingletonCustom.Filename(AdvancedZoneTextFile).GetSetting<string>("Zones", zone);
            }
            catch (Exception ex)
            {
                base.NotifyClient($"GetZoneText Error {ex.HResult} ({ex.Message}) in procedure GetZoneText of Module ADVNetManager", false);
                result = $"Error getting text for Zone {zone}";
            }

            return result;
        }
    }
    #endregion
}

