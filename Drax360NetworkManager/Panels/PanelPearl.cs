#region usings
using System;
using System.IO.Ports;
using System.Text;
using System.Threading;
#endregion

namespace DraxTechnology.Panels
{
    internal class PanelPearl : AbstractPanelId3k
    {
        // Inbound module addresses are reported to AMX at +100
        // (GetModuleAddressOffset in the base) — same convention as Notifier.
        private const int kModuleAddressMin = 100;

        public override string FakeString =>
            /* Pearl
            >IS0001C000000000000BE7\r
            >IE0220611450330000000BDD\r
            >IE0102411527000100001S01030000000000"OFFICE P1?DEV ROOM ZONE 1"1A7\r */
            ">IE0220611450330000000BDD\r";
        public override string PanelVersion => "1.0.0.0";
        protected override string AnaloguePanelName => "Pearl";

        public PanelPearl(string baselogfolder, string identifier)
            : base(baselogfolder, identifier, "PRLMan", "PRL")
        {
            gbHalfDuplex           = false;
            UseHalfDuplexGatedSend = false;

            if (!String.IsNullOrEmpty(identifier))
            {
                heartbeat_timer = new Timer(heartbeat_timer_callback, this.Identifier, 1000, HeartbeatIntervalSeconds * 1000);
                // Same key every other panel driver reads (Taktis precedent,
                // offset 2000 site) — the VB read [Panel1] Amx1Offset, but the
                // client settings form writes the service's key.
                this.Offset = base.GetSetting<int>(ksettingsetupsection, "giAmx1Offset");
            }
        }

        // ----------------------------------------------------------------
        // Pearl adds case 26 (UnmonitoredRelayOutput) to the device-type table
        // ----------------------------------------------------------------
        public override void GetDeviceTypeText(int piDeviceType)
        {
            base.GetDeviceTypeText(piDeviceType);
            if (piDeviceType == 26)
            {
                gsDeviceText = "Unmonitored Relay Output";
            }
        }

        // ----------------------------------------------------------------
        // Pearl-specific events — handled before the shared switch
        // ----------------------------------------------------------------
        protected override bool HandlePanelSpecificEvent(int eventcode, Id3kParseState st, ref bool on)
        {
            switch ((enmPRLEventType)eventcode)
            {
                case enmPRLEventType.FireDisabled:
                    st.gsTextField = "Fire Disabled";
                    Console.WriteLine(DateTime.Now + ": " + st.gsTextField);
                    st.gAlarmType  = enmPRLAlarmType.TestModeFire.ToString();
                    // Pearl does NOT set bDontSendToAMX for FireDisabled (Notifier does)
                    return true;

                case enmPRLEventType.FireCleared:
                    st.gAlarmType  = enmPRLAlarmType.Fire.ToString();
                    st.gsTextField = "Fire Cleared";
                    Console.WriteLine(DateTime.Now + ": " + st.gsTextField);
                    // Pearl does NOT set bDontSendToAMX for FireCleared (Notifier does)
                    return true;

                case enmPRLEventType.MissingCleared:
                    st.gAlarmType  = enmPRLAlarmType.Fault.ToString();
                    st.gsTextField = "Missing Cleared";
                    Console.WriteLine(DateTime.Now + ": " + st.gsTextField);
                    // Pearl does NOT set bDontSendToAMX for MissingCleared (Notifier does)
                    return true;

                case enmPRLEventType.Deviceenabled:
                    Console.WriteLine(DateTime.Now + ": Device " + (int)st.giAddressNumber + " Enabled");
                    st.gAlarmType  = enmPRLAlarmType.Isolate.ToString();
                    st.gsTextField = "Device " + (int)st.giAddressNumber + " Enabled";
                    on = false;
                    return true;

                case enmPRLEventType.Devicedisabled:
                    st.gAlarmType  = enmPRLAlarmType.Isolate.ToString();
                    st.gsTextField = "Device " + (int)st.giAddressNumber + " Disabled";
                    Console.WriteLine(DateTime.Now + ": Device " + (int)st.giAddressNumber + " Disabled");
                    return true;

                case enmPRLEventType.SounderEnabled:  // 169 — Pearl: StatusEvent/addr=6; Notifier: NOTIsolate
                    st.gAlarmType       = enmPRLAlarmType.StatusEvent.ToString();
                    st.giAddressNumber  = 6;
                    st.gsTextField      = "Sounder Enabled";
                    return true;

                case enmPRLEventType.SounderDisabled:  // 159 — Pearl: StatusEvent/addr=6; Notifier: NOTIsolate
                    st.gAlarmType       = enmPRLAlarmType.StatusEvent.ToString();
                    st.giAddressNumber  = 6;
                    st.gsTextField      = "Sounder Disabled";
                    return true;

                case enmPRLEventType.PowerRestart:  // 146
                    st.gAlarmType       = enmPRLAlarmType.StatusEvent.ToString();
                    st.giAddressNumber  = 98;
                    st.gsTextField      = "Power Restart";
                    st.bOneShotReset    = true;
                    return true;

                case enmPRLEventType.Evacuate:  // 138 — Pearl does NOT set bOneShotReset (Notifier does)
                    st.gAlarmType       = enmPRLAlarmType.StatusEvent.ToString();
                    st.giAddressNumber  = 1;
                    st.gsTextField      = "Evacuate";
                    st.getDeviceText    = false;
                    Console.WriteLine(DateTime.Now + ": " + st.gsTextField);
                    return true;

                case enmPRLEventType.EnableZone:  // 136 — Pearl uses DisableZone alarm type
                    st.gAlarmType  = enmPRLAlarmType.DisableZone.ToString();
                    st.gsTextField = "Zone " + st.zone + " Enabled";
                    on = false;
                    Console.WriteLine(DateTime.Now + ": Zone " + st.zone + " Enabled");
                    return true;

                case enmPRLEventType.DisableZone:  // 137 — Pearl uses DisableZone alarm type
                    st.gAlarmType  = enmPRLAlarmType.DisableZone.ToString();
                    st.gsTextField = "Zone " + st.zone + " Disabled";
                    Console.WriteLine(DateTime.Now + ": Zone " + st.zone + " Disabled");
                    return true;

                // Pearl suppresses only these three (Notifier suppresses more)
                case enmPRLEventType.NetworkSilenceSounders:  // 154
                case enmPRLEventType.NetworkZoneInFault:      // 199
                case enmPRLEventType.NetworkZoneInTest:       // 194
                    st.bDontSendToAMX = true;
                    return true;

                default:
                    return false;
            }
        }

        // ----------------------------------------------------------------
        // send_message — Pearl wire format: body + \r only (no checksum appended)
        // ----------------------------------------------------------------
        public override void send_message(ActionType action, string passedvalues)
        {
            ParsePassedValues(passedvalues, out int node, out int loop, out int zone, out int device);

            // AMX identifies an offset site's panels as (node + giAmx1Offset), so
            // strip the offset before the node reaches the wire — mirrors the
            // Taktis fix (VB frmTAKNetworkManager: Dat(13) - giAmx1Offset).
            // Client-originated commands carry the raw node and pass untouched.
            if (this.Offset > 0 && node > this.Offset)
                node -= this.Offset;

            // Inbound reporting adds GetModuleAddressOffset (=100) to module
            // addresses (sensor 'M'), so AMX knows Pearl modules at 100+ —
            // strip it back off and route to the module frame on the way out,
            // mirroring PanelNotifier. Without this, a disable on a module
            // AMX saw at 101 went to the wire as "S101": three digits in a
            // two-digit field with the wrong sensor flag, and the command
            // silently failed.
            if (device >= kModuleAddressMin)
            {
                action = action switch
                {
                    ActionType.kDISABLEDEVICE => ActionType.kDISABLEMODULE,
                    ActionType.kENABLEDEVICE  => ActionType.kENABLEMODULE,
                    _                          => action,
                };
            }

            DateTime now       = DateTime.Now;
            int iDayOfWeek     = (int)now.DayOfWeek + 1;
            string sHH         = now.Hour.ToString("D2");
            string sMM         = now.Minute.ToString("D2");
            string sSS         = now.Second.ToString("D2");

            string message = "";

            if (action == ActionType.kEVACTUATE)
                message = $">IE00138{iDayOfWeek}{sHH}{sMM}{sSS}{loop:D2}{zone:D5}";

            if (action == ActionType.kRESET)
                message = $">IE{node:D2}129{iDayOfWeek}{sHH}{sMM}{sSS}{loop:D2}{zone:D5}";

            if (action == ActionType.kRESETNETWORK)
                message = $">IE00129{iDayOfWeek}{sHH}{sMM}{sSS}{loop:D2}{zone:D5}";

            if (action == ActionType.kSILENCE)
                message = $">IE{node:D2}131{iDayOfWeek}{sHH}{sMM}{sSS}{loop:D2}{zone:D5}";

            // Mute Buzzers: as Silence with 132 (Phil's VB, Case PRLMuteBuzzers).  It was
            // missing, so Mute did nothing on this panel (Mike, 2026-12-08).
            if (action == ActionType.kMUTEBUZZERS)
                message = $">IE{node:D2}132{iDayOfWeek}{sHH}{sMM}{sSS}{loop:D2}{zone:D5}";

            // Pearl DISABLE/ENABLE DEVICE appends trailing "00" (Notifier does not)
            if (action == ActionType.kDISABLEDEVICE)
                message = $">IE{node:D2}024{iDayOfWeek}{sHH}{sMM}{sSS}{loop:D2}{zone:D5}S{device:D2}00";

            if (action == ActionType.kENABLEDEVICE)
                message = $">IE{node:D2}023{iDayOfWeek}{sHH}{sMM}{sSS}{loop:D2}{zone:D5}S{device:D2}00";

            if (action == ActionType.kDISABLEMODULE)
                message = $">IE{node:D2}024{iDayOfWeek}{sHH}{sMM}{sSS}{loop:D2}{zone:D5}M{(device >= kModuleAddressMin ? device - kModuleAddressMin : device):D2}00";

            if (action == ActionType.kENABLEMODULE)
                message = $">IE{node:D2}023{iDayOfWeek}{sHH}{sMM}{sSS}{loop:D2}{zone:D5}M{(device >= kModuleAddressMin ? device - kModuleAddressMin : device):D2}00";

            if (action == ActionType.kDISABLEZONE)
                message = $">IE00137{iDayOfWeek}{sHH}{sMM}{sSS}00{zone:D5}";

            if (action == ActionType.kENABLEZONE)
                message = $">IE00136{iDayOfWeek}{sHH}{sMM}{sSS}00{zone:D5}";

            if (string.IsNullOrEmpty(message)) return;

            // Pearl does not append a checksum — just terminate with \r.
            // SendFrame, not a SendChar loop: the char loop wrote outside
            // queueLock, so the 20 s heartbeat's >IQS could interleave with a
            // half-sent command into one garbage frame — the exact failure the
            // SendFrame comment block in AbstractPanel documents from the
            // 2026-07-29 Inspire trace. Same bytes, sent atomically.
            string frame = message + "\r";
            SendFrame(frame);

            Console.WriteLine(DateTime.Now + ": " + frame.Replace("\r", "") + " Sent to panel");
        }

        // Extended Device Status Request (099-048 section 3.3.4.1). The panel
        // answers asynchronously with ">ISE", decoded in AbstractPanelId3k.
        // Full-duplex request format: no checksum, just the \r terminator.
        public override void Analogue(string passedvalues)
        {
            ParsePassedValues(passedvalues, out int node, out int loop, out _, out int device);

            // Same offset strip as send_message — the VB subtracts giAmx1Offset
            // on the AMX analogue request too (frmPRLNetworkManager: - giAmx1Offset).
            if (this.Offset > 0 && node > this.Offset)
                node -= this.Offset;

            string frame = Id3kExtendedDeviceStatus.BuildStatusRequestBody(node, loop, device) + "\r";

            EnqueueAnalogueRequest(frame);
        }
    }
}
