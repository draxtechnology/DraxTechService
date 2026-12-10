
#region usings
using System;
using System.Collections.Generic;
using System.IO.Ports;
using System.Linq;
using System.Reflection.Emit;
using System.Runtime.InteropServices;
using System.Text;
using System.Timers;
#endregion

namespace DraxTechnology.Panels
{
    internal class PanelGent : AbstractPanel
    {
        #region constants
        const byte kzerobyte = 0x00;
        const byte kackbyte = 0x06;
        const byte kheartbeatdelayseconds = 60;
        const int kchunksize = 59;
        // Response timeout
        private const int RESPONSE_TIMEOUT = 90; // mSec = 2 Sec
        private const int RESPONSE_TIMEOUT_EXTENDED = 30; // mSec = 9.5 Sec
        private const int RESPONSE_TIMEOUT_SUPER_EXTENDED = 32;
        #endregion

        private bool connectionLostNotified = false;
        private DateTime lastSuccessfulResponse = DateTime.MinValue;
        private System.Timers.Timer pollTimer;
        private int g_intResponseTimeout = RESPONSE_TIMEOUT;
        private int gbDisplayChkSumFails = 0;
        private int gbExtendedText = 0;
        private string gsExtendedTextPath = "";
        private int gbNWMDisplayUnknownEvents = 0;
        private int gbOutstationFaultGenFault = 0;
        private int gbDisablePanelText = 0;
        private readonly List<int> _activeFaults = new List<int>();
        private readonly List<int> _activeFires = new List<int>();
        private bool _panelInFire = false;
        private Boolean bOneShotReset;
        public int glNumHeartbeats = 0;
        public int glNumMessages = 0;
        public override int NumHeartbeats => glNumHeartbeats;
        public override int NumMessages => glNumMessages;
        public override string FakeString
        {
            get
            {
                // two messages are sent, so we return the same message twice
                string msg = "";
                msg += "\0\0\0\0X\u0002@\0\0\0\0\u0002/\v\u0017\u0006\u0019\0\0\0\0\0\u0003\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\u0001\u000f";
                return msg;
            }
        }
        public override string PanelVersion => "1.0.0.0";

        public PanelGent(string baselogfolder, string identifier) : base(baselogfolder, identifier, "GenMan", "GEN")
        {
            if (!String.IsNullOrEmpty(identifier))
            {
                heartbeat_timer = new System.Threading.Timer(heartbeat_timer_callback, this.Identifier, 500, kheartbeatdelayseconds * 1000);
                this.Offset = base.GetSetting<int>(ksettingsetupsection, "giAmx1Offset");
            }
        }

        public override void Parse(byte[] buffer)
        {
            // Strip all leading 00-06-00-06 sequences
            while (buffer.Length > 3 &&
                   buffer[0] == 0x00 && buffer[1] == 0x06 &&
                   buffer[2] == 0x00 && buffer[3] == 0x06)
            {
                byte[] bufferNew = new byte[buffer.Length - 4];
                Array.Copy(buffer, 4, bufferNew, 0, buffer.Length - 4);
                buffer = bufferNew;

                this.NotifyClient("Stripped 00-06-00-06 from beginning", false);
            }

            // Always add whatever remains
            this.buffer.AddRange(buffer);

            // Chunk from rolling buffer
            var chunks = Elements.Chunker(this.buffer.ToArray(), kchunksize);

            bool clean = true;
            foreach (var chunk in chunks)
            {
                if (!processmessage(chunk))
                {
                    clean = false;
                }
            }
            if (clean)
            {
                // Remove only the processed bytes, keep leftovers
                int processedBytes = chunks.Count * kchunksize;
                if (processedBytes > 0)
                {
                    this.buffer.RemoveRange(0, processedBytes);
                }
            }
            else
            {
                this.buffer.Clear();
            }
        }

        private bool processmessage(byte[] chunk)
        {
            glNumMessages++;
            if (glNumMessages > 1000000)
            {
                glNumMessages = 0;
            }

            string hex = BitConverter.ToString(chunk);
            this.NotifyClient("Received: " + hex, false);

            // test checksum
            int piMSB = chunk[chunk.Length - 2];
            int piLSB = chunk[chunk.Length - 1];
            int oiMSB, oiLSB;
            if (!gentchecksumvalidation(piMSB, piLSB, chunk, out oiMSB, out oiLSB))
            {
                this.NotifyClient("Checksum Error: " + " piMSB: " + piMSB + " piLSB: " + piLSB + " oiMSB: " + oiMSB + " oiLSB: " + oiLSB, false);

                string sEventCode1 = "";
                int sPanelNumber1 = 0;
                for (int i = 0; i < 11; i++)
                {
                    byte b = chunk[i];
                    int intb = Convert.ToInt32(b);
                    switch (i)
                    {
                        case 0:
                            sEventCode1 = intb.ToString();
                            break;
                        case 1:
                            sEventCode1 += intb.ToString();
                            break;
                        case 10:
                            sPanelNumber1 = intb;
                            break;
                    }
                }
                if (gbDisplayChkSumFails != 0)
                {
                    int evnum1 = CSAMXSingleton.CS.MakeInputNumber(sPanelNumber1, 0, 13, 15);
                    string message1 = "Chksum Fail: Evt Code : " + sEventCode1;
                    CSAMXSingleton.CS.SendAlarmToAMX(evnum1, message1, "", "");
                    CSAMXSingleton.CS.FlushMessages();
                }
                return false;
            }

            string sEventCode = "";
            int AddressNumber = 0;
            int sChannelNumber = 0;
            string sSectorBitArray = "";
            int sZoneNumber = 0;
            int sLoopNumber = 0;
            int sPanelNumber = 0;
            int sDomainNumber = 0;
            int sMasterSector = 0;
            string sTime = "";
            string sEventParam = "";
            string gsTextField = "";
            bOneShotReset = false;
            for (int i = 0; i < 25; i++)
            {
                byte b = chunk[i];
                int intb = Convert.ToInt32(b);
                switch (i)
                {
                    case 0:
                        sEventCode = intb.ToString();
                        break;
                    case 1:
                        sEventCode += intb.ToString();
                        break;
                    case 2:
                        AddressNumber = intb;
                        break;
                    case 3:
                        sChannelNumber = intb;
                        break;
                    case 4:
                    case 5:
                    case 6:
                    case 7:
                        sSectorBitArray += intb.ToString();
                        break;
                    case 8:
                        // Spec SPEC6201.003 §3 byte 8: Zone Number (0-128, single byte).
                        sZoneNumber = intb;
                        break;
                    case 9:
                        sLoopNumber = intb;
                        break;
                    case 10:
                        sPanelNumber = intb;
                        break;
                    case 11:
                    case 12:
                    case 13:
                    case 14:
                    case 15:
                    case 16:
                        // Spec SPEC6201.003 §3 bytes 11-16: Sec/Min/Hour/Day/Month/Year.
                        // Was previously folding byte 16 (year) into sZoneNumber by
                        // mistake, leaving sTime one byte short.
                        sTime += intb.ToString();
                        break;
                    case 17:
                        sDomainNumber = intb;
                        break;
                    case 18:
                        sMasterSector = intb;
                        break;
                    case 19:
                    case 20:
                    case 21:
                    case 22:
                    case 23:
                    case 24:
                        sEventParam += intb.ToString();
                        break;
                    default:
                        break;
                }
            }

            for (int i = 25; i < 57; i++)
            {
                byte b = chunk[i];
                if (b == 0) continue;
                gsTextField += (char)b;
            }
            base.NotifyClient("Get Text : " + gsTextField);

            int sMSB = 0;
            int sLSB = 0;

            if (sEventCode.Length > 2)
            {
                sMSB = Convert.ToInt32(sEventCode.Substring(0, 2));
                sLSB = Convert.ToInt32(sEventCode.Substring(2, 1));
            }
            else
            {
                sMSB = Convert.ToInt32(sEventCode.Substring(0, 1));
                sLSB = Convert.ToInt32(sEventCode.Substring(1, 1));
            }

            int p1 = 0;
            int p2 = sPanelNumber;
            int p3 = sLoopNumber;
            int p4 = AddressNumber;
            string message2 = "";
            string message3 = "";
            bool on = true;

            int evnum = 0;

            switch (sMSB)
            {
                case 0:
                    switch (sLSB)
                    {
                        case 0:  // Handshake
                            base.NotifyClient("********* Handshake ************");
                            // VB GENNetManager.bas:1414: Mid(gsEventParam,1,2) = fire count → addr 54
                            if (Convert.ToInt32(sEventParam.Substring(0, 2)) > 0)
                            {
                                int giNoOfFires = Convert.ToInt32(sEventParam.Substring(0, 2));
                                message2 = giNoOfFires.ToString() + " Panel(s) in Fire";
                                p1 = 15; p2 = 1;
                                p3 = 0; p4 = 54;
                                p2 = p2 + this.Offset;
                                evnum = CSAMXSingleton.CS.MakeInputNumber(p2, p3, p4, p1);
                                send_response_amx_and_serial(evnum, "", message2);
                            }
                            if (Convert.ToInt32(sEventParam.Substring(2, 2)) > 0)
                            {
                                int giNoOfFaults = Convert.ToInt32(sEventParam.Substring(2, 2));
                                message2 = giNoOfFaults.ToString() + " Panel(s) in Fault Condition";

                                p1 = 15; p2 = 1;
                                p3 = 0; p4 = 55;

                                p2 = p2 + this.Offset;

                                evnum = CSAMXSingleton.CS.MakeInputNumber(p2, p3, p4, p1);
                                send_response_amx_and_serial(evnum, "", message2);
                            }
                            if (Convert.ToInt32(sEventParam.Substring(4, 2)) > 0)
                            {
                                int giNoOfDisable = Convert.ToInt32(sEventParam.Substring(4, 2));
                                message2 = giNoOfDisable.ToString() + " Panel(s) in Disablement";

                                p1 = 15; p2 = 1;
                                p3 = 0; p4 = 56;

                                p2 = p2 + this.Offset;

                                evnum = CSAMXSingleton.CS.MakeInputNumber(p2, p3, p4, p1);
                                send_response_amx_and_serial(evnum, "", message2, message3);
                            }
                            break;

                        case 1:
                            base.NotifyClient("********* Fire Reset ************");
                            // Clear every fire previously dispatched to AMX so the
                            // individual points (Call Point devices and panel-level
                            // addr 54) come out of the alarmed state. Legacy
                            // GENNetManager.bas:1760-1790 walks garyAlarmsSent and
                            // emits a cleared message for each, then a final
                            // "Panel or Panels In Fire Cleared" if gbPanelInFire.
                            clear_tracked_fires();

                            message2 = "Reset";
                            bOneShotReset = true;
                            p1 = 15; p2 = sPanelNumber;
                            p3 = 0; p4 = 9;

                            p2 = p2 + this.Offset;
                            // Momentary ON pulse — matches Alarms Silenced (case 4),
                            // Alarms Sounded (case 5), Cancel Buzzer (case 17/18).
                            // The OneShot below (attribute 13 = 1) clears it. Sending
                            // this with on=false meant AMX received "input off" with
                            // nothing ever turned on to react to, so the panel-level
                            // Reset never appeared on AMX (Mike's #7).

                            evnum = CSAMXSingleton.CS.MakeInputNumber(p2, p3, p4, p1);
                            send_response_amx_and_serial(evnum, "", message2);
                            break;

                        case 2:   // Faults Cleared (legacy VB: FaultsCleared)
                            on = false;
                            base.NotifyClient("********* Faults Cleared ************ " + AddressNumber);
                            message2 = "Faults Cleared";
                            p2 = sPanelNumber;
                            if (AddressNumber == 0)
                            {
                                // Loop-level fault clear. Legacy
                                // GENNetManager.bas:1079-1118 maps loops 1..16 to
                                // p4 21..36 and zeros the loop number.
                                p1 = 15;
                                p3 = 0;
                                if (sLoopNumber >= 1 && sLoopNumber <= 16)
                                    p4 = 20 + sLoopNumber;
                            }
                            else
                            {
                                // Device-level fault clear. Legacy line 1121:
                                // p1=8, loop and device address pass through.
                                p1 = 8;
                                p3 = sLoopNumber;
                                p4 = AddressNumber;
                            }
                            p2 = p2 + this.Offset;

                            evnum = CSAMXSingleton.CS.MakeInputNumber(p2, p3, p4, p1, on);
                            //  send_response_amx_and_serial(evnum, "", message2);
                            clear_tracked_faults();
                            break;

                        case 3:   // Disablement Cleared (legacy VB: DisablementsCleared)
                            on = false;
                            base.NotifyClient("********* Disabled Cleared ************");
                            if (AddressNumber == 0)
                            {
                                // Zone- or card/loop-level disablement clear.
                                // Legacy GENNetManager.bas:1252-1296 maps loops 1..16
                                // to p4 37..52 and clears giLoopNumber. The zone-level
                                // case (loop 0) mirrors the symmetric Disable-Set
                                // branch (line 1183) which uses 53.
                                message2 = "Zone Enable";
                                p1 = 15;
                                p4 = (sLoopNumber >= 1 && sLoopNumber <= 16) ? 36 + sLoopNumber : 53;
                                p3 = 0;
                            }
                            else
                            {
                                message2 = "Device Enable";
                                p1 = 4;
                                p3 = sLoopNumber;
                                p4 = AddressNumber;
                            }
                            p2 = sPanelNumber + this.Offset;

                            evnum = CSAMXSingleton.CS.MakeInputNumber(p2, p3, p4, p1, on);
                            send_response_amx_and_serial(evnum, "", message2);

                            // The 0x03 itself carries no zone/device identity, so
                            // the booked rows are the only route to per-row clears:
                            // VB GENNetManager.bas:1832-1887 walks garyDisableSent
                            // filtered by the reporting panel's node and resets each
                            // row. Clear strips the ON bit, mirroring
                            // clear_tracked_faults.
                            foreach (int booked in disabledZones.Sweep(p2))
                            {
                                int clearEvnum = booked & 0x7FFFFFFF;
                                this.NotifyClient("Clearing disablement evnum: " + clearEvnum, false);
                                CSAMXSingleton.CS.SendAlarmToAMX(clearEvnum, "", "Disablements Cleared", "");
                            }
                            CSAMXSingleton.CS.FlushMessages();
                            break;

                        case 4:
                            base.NotifyClient("********* Alarms Silenced ************");
                            message2 = "Alarms Silenced";
                            bOneShotReset = true;
                            p1 = 15; p2 = sPanelNumber;
                            p3 = 0; p4 = 10;

                            p2 = p2 + this.Offset;

                            evnum = CSAMXSingleton.CS.MakeInputNumber(p2, p3, p4, p1);
                            send_response_amx_and_serial(evnum, "", message2);
                            break;

                        case 5:
                            base.NotifyClient("********* Alarms Sounded ************");
                            message2 = "Alarms Sounded";
                            bOneShotReset = true;
                            p1 = 15; p2 = sPanelNumber;
                            p3 = 0; p4 = 1;

                            p2 = p2 + this.Offset;

                            evnum = CSAMXSingleton.CS.MakeInputNumber(p2, p3, p4, p1);
                            send_response_amx_and_serial(evnum, "", message2);
                            break;

                        default:
                            base.NotifyClient("********* Unknown ************");
                            this.NotifyClient("Unknown sMSB: " + sMSB + " sLSB: " + sLSB, false);
                            if (gbNWMDisplayUnknownEvents != 0)
                            {
                                int evnum1 = CSAMXSingleton.CS.MakeInputNumber(sPanelNumber, 0, 13, 15);
                                string message1 = "Unknown sMSB: " + sMSB + " sLSB: " + sLSB;
                                CSAMXSingleton.CS.SendAlarmToAMX(evnum1, message1, "", "");
                                CSAMXSingleton.CS.FlushMessages();
                            }
                            break;
                    }
                    break;

                case 1:
                    if (sLSB == 8)
                    {
                        base.NotifyClient("********* Cancel Buzzer ************");
                        message2 = "Cancel Buzzer";
                        bOneShotReset = true;
                        // VB GENNetManager.bas: iInputType=15, giAddressNumber=12 for CancelBuzzer
                        p1 = 15; p2 = sPanelNumber;
                        p3 = 0; p4 = 12;

                        p2 = p2 + this.Offset;

                        evnum = CSAMXSingleton.CS.MakeInputNumber(p2, p3, p4, p1);
                        send_response_amx_and_serial(evnum, "", message2);
                    }
                    else
                    {
                        this.NotifyClient("Unknown sMSB: " + sMSB + " sLSB: " + sLSB, false);
                        if (gbNWMDisplayUnknownEvents != 0)
                        {
                            int evnum1 = CSAMXSingleton.CS.MakeInputNumber(sPanelNumber, 0, 13, 15);
                            string message1 = "Unknown sMSB: " + sMSB + " sLSB: " + sLSB;
                            CSAMXSingleton.CS.SendAlarmToAMX(evnum1, message1, "", "");
                            CSAMXSingleton.CS.FlushMessages();
                        }
                        break;
                    }
                    break;

                case 2:
                    switch (sLSB)
                    {
                        case 1:
                            base.NotifyClient("********* Super Visory On ************");
                            message2 = "Supervisory On";
                            p1 = 15; p2 = sPanelNumber;
                            p3 = 0; p4 = 12;

                            p2 = p2 + this.Offset;

                            evnum = CSAMXSingleton.CS.MakeInputNumber(p2, p3, p4, p1);
                            send_response_amx_and_serial(evnum, "", message2);
                            break;

                        case 2:
                            base.NotifyClient("********* Super Visory Off ************");
                            message2 = "Supervisory Off";
                            p1 = 15; p2 = sPanelNumber;
                            p3 = 0; p4 = 12;

                            p2 = p2 + this.Offset;

                            evnum = CSAMXSingleton.CS.MakeInputNumber(p2, p3, p4, p1, false);
                            send_response_amx_and_serial(evnum, "", message2);
                            break;

                        default:
                            base.NotifyClient("********* Unknown ************");
                            this.NotifyClient("Unknown sMSB: " + sMSB + " sLSB: " + sLSB, false);
                            if (gbNWMDisplayUnknownEvents != 0)
                            {
                                int evnum1 = CSAMXSingleton.CS.MakeInputNumber(sPanelNumber, 0, 13, 15);
                                string message1 = "Unknown sMSB: " + sMSB + " sLSB: " + sLSB;
                                CSAMXSingleton.CS.SendAlarmToAMX(evnum1, message1, "", "");
                                CSAMXSingleton.CS.FlushMessages();
                            }
                            break;
                    }
                    break;

                case 4:
                    // Legacy GENNetManager.bas:1393-1396 maps SystemFault (sMSB=4,
                    // e.g. battery primary fault) to address 11, not 55. Address 55
                    // is the panel-in-fault count path driven by the Handshake
                    // (case 0/0 above), which is a separate event from the panel.
                    base.NotifyClient("********* System Fault ************");
                    message2 = "System Fault";
                    p1 = 15; p2 = sPanelNumber;
                    p3 = 0; p4 = 11;

                    p2 = p2 + this.Offset;

                    evnum = CSAMXSingleton.CS.MakeInputNumber(p2, p3, p4, p1);
                    send_response_amx_and_serial(evnum, "", message2);
                    break;

                case 5:
                    base.NotifyClient("********* Out Station Loop Fault ************");
                    if (AddressNumber == 0)
                    {
                        AddressNumber = sLoopNumber + 20;
                        p1 = 15; p2 = sPanelNumber;
                        p3 = 0; p4 = AddressNumber;
                    }
                    else
                    {
                        if (gbOutstationFaultGenFault != 0)
                        {
                            p1 = 8; p2 = sPanelNumber;
                            p3 = sLoopNumber; p4 = AddressNumber;
                        }
                        else
                        {
                            if (sChannelNumber > 0)
                            {
                                message2 = "OutStation - Channel " + sChannelNumber; // Out Station Loop Fault
                                p1 = sChannelNumber switch
                                {
                                    1 => 3,
                                    2 => 5,
                                    3 => 7,
                                    4 => 9,
                                    _ => 8
                                };
                            }
                            else
                            {
                                message2 = gsTextField;
                                p1 = 8; p2 = sPanelNumber;
                                p3 = sLoopNumber; p4 = AddressNumber;
                            }
                        }
                    }

                    p2 = p2 + this.Offset;

                    evnum = CSAMXSingleton.CS.MakeInputNumber(p2, p3, p4, p1);
                    track_fault(evnum);
                    send_response_amx_and_serial(evnum, "", message2);
                    break;

                case 7:
                    base.NotifyClient("********* Disablement ************");
                    if (AddressNumber == 0)
                    {
                        message2 = "Zone Disablement";
                        p1 = 15;

                        switch (sLoopNumber)
                        {
                            case 0: p4 = 53; break;
                            case 1: p4 = 37; break;
                            case 2: p4 = 38; break;
                            case 3: p4 = 39; break;
                            case 4: p4 = 40; break;
                            case 5: p4 = 41; break;
                            case 6: p4 = 42; break;
                            case 7: p4 = 43; break;
                            case 8: p4 = 44; break;
                            case 9: p4 = 45; break;
                            case 10: p4 = 46; break;
                            case 11: p4 = 47; break;
                            case 12: p4 = 48; break;
                            case 13: p4 = 49; break;
                            case 14: p4 = 50; break;
                            case 15: p4 = 51; break;
                            case 16: p4 = 52; break;
                        }
                        // Zone disablement was computing p4 but never calling MakeInputNumber
                        // or send_response_amx_and_serial — zone disablements were silently dropped.
                        p2 = sPanelNumber + this.Offset;
                        evnum = CSAMXSingleton.CS.MakeInputNumber(p2, 0, p4, p1);
                        // Book for the 0x03 sweep (case 3) — keyed by the
                        // offsetted panel node, VB garyDisableSent
                        // (GENNetManager.bas:1701-1712).
                        disabledZones.Book(p2, evnum);
                        send_response_amx_and_serial(evnum, "", message2);
                    }
                    else
                    {
                        message2 = "Device Disablement";
                        p1 = 4;
                        p2 = sPanelNumber;
                        p3 = sLoopNumber;
                        p4 = AddressNumber;
                        p2 = p2 + this.Offset;


                        p2 = sPanelNumber;
                        p3 = sLoopNumber;

                        p2 = p2 + this.Offset;

                        evnum = CSAMXSingleton.CS.MakeInputNumber(p2, p3, p4, p1);
                        disabledZones.Book(p2, evnum);
                        send_response_amx_and_serial(evnum, "", message2, message3);
                    }
                    break;

                case 9:
                    base.NotifyClient("********* Fire ************");
                    if (sLSB == 0)  // Call Point
                    {
                        message2 = gsTextField;
                        p1 = 0; p2 = sPanelNumber;
                        p3 = sLoopNumber; p4 = AddressNumber;

                        p2 = p2 + this.Offset;
                    }
                    else
                    {
                        message2 = "Fire";
                        p1 = 15; p2 = sPanelNumber;
                        p3 = sLoopNumber; p4 = 54;

                        p2 = p2 + this.Offset;
                    }
                    evnum = CSAMXSingleton.CS.MakeInputNumber(p2, p3, p4, p1);
                    track_fire(evnum, isPanelLevel: sLSB != 0);
                    send_response_amx_and_serial(evnum, "", message2);
                    break;

                case 10:
                    base.NotifyClient("********* Super Fire ************");
                    message2 = "Super Fire";
                    p1 = 15; p2 = sPanelNumber;
                    p3 = sLoopNumber; p4 = 54;

                    p2 = p2 + this.Offset;

                    evnum = CSAMXSingleton.CS.MakeInputNumber(p2, p3, p4, p1);
                    track_fire(evnum, isPanelLevel: true);
                    send_response_amx_and_serial(evnum, "", message2);
                    break;

                case 18:
                    message2 = "Cancel Buzzer";
                    p1 = 15; p2 = sPanelNumber;
                    p3 = 0; p4 = 12; // VB GENNetManager.bas: giLoopNumber=0 for CancelBuzzer

                    p2 = p2 + this.Offset;

                    evnum = CSAMXSingleton.CS.MakeInputNumber(p2, p3, p4, p1);
                    send_response_amx_and_serial(evnum, "", message2);
                    break;

                default:
                    this.NotifyClient("Unknown sMSB: " + sMSB + " sLSB: " + sLSB, false);
                    if (gbNWMDisplayUnknownEvents != 0)
                    {
                        int evnum1 = CSAMXSingleton.CS.MakeInputNumber(sPanelNumber, 0, 13, 15);
                        string message1 = "Unknown sMSB: " + sMSB + " sLSB: " + sLSB;
                        CSAMXSingleton.CS.SendAlarmToAMX(evnum1, message1, "", "");
                        CSAMXSingleton.CS.FlushMessages();
                    }
                    break;
            }

            // OneShot finalisation. Legacy GENNetManager.bas:1751 wrote attribute
            // 13 = 1 to the EVM after momentary events (Fire Reset, Alarms
            // Silenced/Sounded, Cancel Buzzer) so AMX auto-clears them. The legacy
            // Sleep 0 / FlushAMX1Messages dance is unnecessary — the AMXTransfer
            // queue + MAK ack already serialises this against the preceding event.
            if (bOneShotReset && evnum != 0)
            {
                base.NotifyClient("OneShot - Force EVM Attribute 13");
                CSAMXSingleton.CS.ForceEvmAttribute(evnum, 13, 1);
                CSAMXSingleton.CS.FlushMessages();
            }

            return true;
        }

        private void send_response_amx_and_serial(int evnum, string message1, string message2, string message3 = "")
        {
            string friendlymessage = message2 + (message3.Length > 0 ? (" " + message3) : "");

            // Signal the event back to the main service, so that it can be logged
            this.NotifyClient("friendlymessage: " + friendlymessage, false);

            if (serialsend(new byte[] { kzerobyte, kackbyte, kzerobyte, kackbyte }))
            {
                byte[] bytesToLog = new byte[] { kzerobyte, kackbyte, kzerobyte, kackbyte };
                string hex = BitConverter.ToString(bytesToLog); // "00-06-00-06"
                this.NotifyClient("ACK Sent: " + hex, false);

                CSAMXSingleton.CS.SendAlarmToAMX(evnum, message1, message2, message3);
                CSAMXSingleton.CS.FlushMessages();
            }
        }
        private bool gentchecksumvalidation(int piMSB, int piLSB, byte[] paryMessage, out int oiMSB, out int oiLSB)
        {
            int iMsgCheckSum = 0;
            for (int i = 0; i < paryMessage.Length - 2; i++)
            {
                iMsgCheckSum += paryMessage[i];
            }

            int iMSB = Convert.ToInt32(iMsgCheckSum / 256);
            int iLSB = iMsgCheckSum % 256;

            oiMSB = iMSB;
            oiLSB = iLSB;

            return piMSB == iMSB && piLSB == iLSB;
        }

        private void CalculateCheckSum(string[] paryMessage, out int piMSB, out int piLSB)
        {
            piMSB = 0;
            piLSB = 0;

            try
            {
                int iMsgCheckSum = 0;

                for (int i = 0; i < paryMessage.Length - 2; i++)
                {
                    if (!string.IsNullOrEmpty(paryMessage[i]) && (int)paryMessage[i][0] != 0)
                    {
                        iMsgCheckSum += (int)paryMessage[i][0];
                    }
                }

                piMSB = iMsgCheckSum / 256;
                piLSB = iMsgCheckSum % 256;
            }
            catch (Exception)
            {
                this.NotifyClient("Checksumvalidation Error:", false);
                this.NotifyClient("piMSB: " + piMSB, false);
                this.NotifyClient("piLSB: " + piLSB, false);
            }
        }

        protected override void heartbeat_timer_callback(object sender)
        {
            base.heartbeat_timer_callback(sender);
            if (serialsend(new byte[] { kzerobyte, kackbyte, kzerobyte, kackbyte }))
            {
                if (connectionLostNotified)
                {
                    int evnum = CSAMXSingleton.CS.MakeInputNumber(1 + Offset, 0, 0, 0, false);   // clear the event from AMX
                    CSAMXSingleton.CS.SendAlarmToAMX(evnum, "Master Panel Offline or Not Responding", "", "");
                    CSAMXSingleton.CS.FlushMessages();
                    connectionLostNotified = false;
                    base.ProcessQueuedCommands();
                }
                lastSuccessfulResponse = DateTime.Now;
                glNumHeartbeats++;
                if (glNumHeartbeats > 1000000)
                {
                    glNumHeartbeats = 0;
                }
            }
        }

        public override void StartUp(int fakemode)
        {
            g_intResponseTimeout = RESPONSE_TIMEOUT;
            int setttingbaudrate = base.GetSetting<int>(ksettingsetupsection, "BaudRate");
            string settingparity = base.GetSetting<string>(ksettingsetupsection, "Parity");
            int settingdatabits = base.GetSetting<int>(ksettingsetupsection, "DataBits");
            int settingstopbits = base.GetSetting<int>(ksettingsetupsection, "StopBits");
            gbDisplayChkSumFails = base.GetSetting<int>(ksettingsetupsection, "DISPLAYCHKSUMFAILS");
            gbNWMDisplayUnknownEvents = base.GetSetting<int>(ksettingsetupsection, "DisplayUnknownEvents");
            gbOutstationFaultGenFault = base.GetSetting<int>(ksettingsetupsection, "OutStationFaultsGenFault");
            gbDisablePanelText = base.GetSetting<int>(ksettingsetupsection, "gbDisablePanelText");
            gbExtendedText = base.GetSetting<int>(ksettingsetupsection, "gbExtendedText");
            gsExtendedTextPath = base.GetSetting<string>(ksettingsetupsection, "ExtendedTextFilePath");
            if (fakemode > 0)
            {
                return;
            }

            // we are a real serial port 
            serialport = new SerialPort(this.Identifier);
            serialport.BaudRate = setttingbaudrate;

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

            serialport.ReadBufferSize = 8000;
            serialport.WriteBufferSize = 200;

            serialport.ReadTimeout = 500;
            serialport.ParityReplace = (byte)0;
            // 1, as the Inspire (1.0.0.61): at 8 a reply shorter than 8 bytes
            // sat unread until more arrived, hiding it from the comms monitor.
            serialport.ReceivedBytesThreshold = 1;
            try
            {
                serialport.Open();
            }
            catch (Exception e)
            {
                base.NotifyClient("Failed To Open " + serialport.PortName + " " + e.ToString(), false);
            }

            if (serialport.IsOpen)
            {
                serialport.DiscardInBuffer();
                serialport.DiscardOutBuffer();
            }

            // Start continuous polling timer (VB6 uses 3000ms interval)
            StartPollingTimer();
            lastSuccessfulResponse = System.DateTime.Now;
        }

        private void StartPollingTimer()
        {
            pollTimer = new System.Timers.Timer(3000); // Poll every 3 seconds like VB6
            pollTimer.Elapsed += PollTimer_Elapsed;
            pollTimer.AutoReset = true;
            pollTimer.Start();
        }

        private void PollTimer_Elapsed(object sender, ElapsedEventArgs e)
        {
            try
            {
                // Level, not edge, was the old behaviour: every 3-second tick
                // re-sent the offline alarm (up to three copies — the checks
                // were independent ifs), flooding the AMX queue by tens of
                // thousands overnight. connectionLostNotified was set but
                // never consulted; the heartbeat's recovery path already
                // clears it, so gate the raise on it: one alarm per outage.
                bool offline =
                    !IsPortStillAvailable() ||
                    serialport?.IsOpen != true ||
                    (lastSuccessfulResponse != DateTime.MinValue && (DateTime.Now - lastSuccessfulResponse).TotalSeconds > g_intResponseTimeout);

                if (offline && !connectionLostNotified)
                {
                    int evnum = CSAMXSingleton.CS.MakeInputNumber(1 + Offset, 0, 0, 0, true);
                    CSAMXSingleton.CS.SendAlarmToAMX(evnum, "Master Panel Offline or Not Responding", "", "");
                    CSAMXSingleton.CS.FlushMessages();
                    connectionLostNotified = true;
                }
            }
            catch (Exception ex)
            {
                NotifyClient("Poll timer error: " + ex.Message, false);
            }
        }
        private bool IsPortStillAvailable()
        {
            // Check if the COM port still exists in the system
            if (serialport == null) return false;
            string[] availablePorts = SerialPort.GetPortNames();
            return availablePorts.Contains(serialport.PortName);
        }
        public override void Evacuate(string passedvalues)
        {
            send_message(ActionType.kEVACTUATE, NwmData.AlarmToAmx, passedvalues);
        }
        public override void Alert(string passedvalues)
        {
        }
        public override void EvacuateNetwork(string passedvalues)
        {
            send_message(ActionType.kEVACTUATENETWORK, NwmData.AlarmToAmx, passedvalues);
        }
        public override void Silence(string passedvalues)
        {
            send_message(ActionType.kSILENCE, NwmData.AlarmToAmx, passedvalues);
        }
        public override void MuteBuzzers(string passedvalues)
        {
            send_message(ActionType.kMUTEBUZZERS, NwmData.AlarmToAmx, passedvalues);
        }
        public override void Reset(string passedvalues)
        {
            send_message(ActionType.kRESET, NwmData.AlarmToAmx, passedvalues);
        }
        public override void DisableDevice(string passedvalues)
        {
            send_message(ActionType.kDISABLEDEVICE, NwmData.IsolationToAmx, passedvalues);
        }
        public override void EnableDevice(string passedvalues)
        {
            send_message(ActionType.kENABLEDEVICE, NwmData.IsolationToAmx, passedvalues);
        }
        public override void DisableZone(string passedvalues)
        {
            send_message(ActionType.kDISABLEZONE, NwmData.IsolationToAmx, passedvalues);
        }
        public override void EnableZone(string passedvalues)
        {
            send_message(ActionType.kENABLEZONE, NwmData.IsolationToAmx, passedvalues);
        }
        public override void Analogue(string passedvalues)
        {
            throw new NotImplementedException();
        }
        private void send_message(ActionType action, NwmData type, string passedvalues)
        {
            ParsePassedValues(passedvalues, out int node, out int loop, out int zone, out int device);
            int giDomainNumber = 0, inputtype = 0;

            DateTime now = DateTime.Now;

            int sHour = now.Hour;
            int sMinute = now.Minute;
            int sSecond = now.Second;

            int sYear = int.Parse(now.ToString("yy"));   // Two-digit year
            int sMonth = int.Parse(now.ToString("MM"));  // Two-digit month
            int sDay = int.Parse(now.ToString("dd"));    // Two-digit day
            int sDayWeek = ((int)now.DayOfWeek + 6) % 7 + 1;// Sunday = 1, Monday = 2, etc.
            bool on = true;

            byte[] gbaryDataToTX = new byte[59];

            string text = action.ToString();

            for (int i = 1; i <= 9; i++)
            {
                gbaryDataToTX[i] = 0;
            }
            if (action == ActionType.kEVACTUATENETWORK)
            {
                gbaryDataToTX[0] = 32;
                text = "Alarms Sounded";
                inputtype = 15;
                loop = 0;
                device = 1;
                node = 0;
            }

            if (action == ActionType.kEVACTUATE)
            {
                gbaryDataToTX[0] = 32;
                text = "Alarms Sounded";
                inputtype = 15;
                loop = 0;
                device = 1;
            }

            if (action == ActionType.kRESET)
            {
                gbaryDataToTX[0] = 20;
                text = "Reset";
                inputtype = 15;
                loop = 0;
                device = 9;
            }

            if (action == ActionType.kSILENCE)
            {
                gbaryDataToTX[0] = 16;
                text = "Alarms Silenced";
                inputtype = 15;
                loop = 0;
                device = 10;
            }

            if (action == ActionType.kMUTEBUZZERS)
            {
                text = "Mute Buzzers";
                gbaryDataToTX[0] = 18;
            }

            if (action == ActionType.kDISABLEDEVICE)
            {
                gbaryDataToTX[0] = 128;
                gbaryDataToTX[1] = 4;
                gbaryDataToTX[2] = (byte)device;
                gbaryDataToTX[8] = (byte)zone;
                gbaryDataToTX[9] = (byte)loop;
                text = "Disable Device";
                inputtype = 4;
            }

            if (action == ActionType.kENABLEDEVICE)
            {
                gbaryDataToTX[0] = 128;
                gbaryDataToTX[1] = 1;
                gbaryDataToTX[2] = (byte)device;
                gbaryDataToTX[8] = (byte)zone;
                gbaryDataToTX[9] = (byte)loop;
                text = "Enable Device";
                inputtype = 4;
                on = false;
            }

            if (action == ActionType.kDISABLEZONE)
            {
                gbaryDataToTX[0] = 144;
                gbaryDataToTX[1] = 4;
                gbaryDataToTX[8] = (byte)zone;
                gbaryDataToTX[9] = (byte)loop;
                text = "Zone Disablement";
                inputtype = 15;

                switch (loop)
                {
                    case 0:
                        device = 53;
                        break;
                    case 1:
                        device = 37;
                        break;
                    case 2:
                        device = 38;
                        break;
                    case 3:
                        device = 39;
                        break;
                    case 4:
                        device = 40;
                        break;
                    case 5:
                        device = 41;
                        break;
                    case 6:
                        device = 42;
                        break;
                    case 7:
                        device = 43;
                        break;
                    case 8:
                        device = 44;
                        break;
                    case 9:
                        device = 45;
                        break;
                    case 10:
                        device = 46;
                        break;
                    case 11:
                        device = 47;
                        break;
                    case 12:
                        device = 48;
                        break;
                    case 13:
                        device = 49;
                        break;
                    case 14:
                        device = 50;
                        break;
                    case 15:
                        device = 51;
                        break;
                    case 16:
                        device = 52;
                        break;
                }
            }

            if (action == ActionType.kENABLEZONE)
            {
                gbaryDataToTX[0] = 144;
                gbaryDataToTX[1] = 1;
                gbaryDataToTX[8] = (byte)zone;
                gbaryDataToTX[9] = (byte)loop;
                text = "Enable Zone";
                inputtype = 15;
                on = false;
                switch (loop)
                {
                    case 0:
                        device = 53;
                        break;
                    case 1:
                        device = 37;
                        break;
                    case 2:
                        device = 38;
                        break;
                    case 3:
                        device = 39;
                        break;
                    case 4:
                        device = 40;
                        break;
                    case 5:
                        device = 41;
                        break;
                    case 6:
                        device = 42;
                        break;
                    case 7:
                        device = 43;
                        break;
                    case 8:
                        device = 44;
                        break;
                    case 9:
                        device = 45;
                        break;
                    case 10:
                        device = 46;
                        break;
                    case 11:
                        device = 47;
                        break;
                    case 12:
                        device = 48;
                        break;
                    case 13:
                        device = 49;
                        break;
                    case 14:
                        device = 50;
                        break;
                    case 15:
                        device = 51;
                        break;
                    case 16:
                        device = 52;
                        break;
                }
            }
            gbaryDataToTX[10] = (byte)node;
            gbaryDataToTX[11] = (byte)sSecond;
            gbaryDataToTX[12] = (byte)sMinute;
            gbaryDataToTX[13] = (byte)sHour;
            gbaryDataToTX[14] = (byte)sDayWeek;
            gbaryDataToTX[15] = (byte)sMonth;
            gbaryDataToTX[16] = (byte)sYear;
            gbaryDataToTX[17] = (byte)giDomainNumber;

            for (int i = 18; i <= 56; i++)
            {
                gbaryDataToTX[i] = 0;
            }

            // Convert byte array to string[] of single-character strings (if needed for checksum function)
            string[] checksumInput = gbaryDataToTX.Select(b => ((char)b).ToString()).ToArray();

            CalculateCheckSum(checksumInput, out int iMSB, out int iLSB);

            // Add checksum bytes
            gbaryDataToTX[57] = (byte)iMSB;
            gbaryDataToTX[58] = (byte)iLSB;

            if (serialsend(gbaryDataToTX))
            {

                node += this.Offset;
                SendEvent("Gent", type, inputtype, text, on, node, loop, device);

                int evnum = CSAMXSingleton.CS.MakeInputNumber(node, loop, device, inputtype, on);

                if (action == ActionType.kDISABLEDEVICE || action == ActionType.kENABLEDEVICE)
                {
                    // Removed Thread.Sleep(200) "VB6 delay" here (2026-05-23):
                    // serialsend already paces serial writes at its own rate,
                    // and the AMX writer queue + MAK ack handles outbound
                    // pacing. The legacy 200 ms pre-write delay was vestigial.
                    send_response_amx_disable(evnum, "", text, "", on);  // TODO VB6 does not do
                }
            }
        }

        public override void SerialPort_Datareceived(object sender, SerialDataReceivedEventArgs e)
        {
            const int kchunksize = 59;  // packet size
            const int maxWaitMs = 500;  // how long to wait for remaining bytes
            const int pollDelayMs = 10; // how often to check

            lastDataReceived = DateTime.Now;
            int waited = 0;

            // Guarded like the base handler: a removed USB adaptor kills the
            // handle mid-event, and BytesToRead/Read then throw on the
            // SerialPort event thread — unhandled there, that takes the whole
            // service down (this override never had the base's guard). The
            // 500 ms accumulate loop widens the exposure window. parseLock
            // serialises overlapped callbacks against the shared parse buffer.
            try
            {
                while (serialport.BytesToRead < kchunksize && waited < maxWaitMs)
                {
                    System.Threading.Thread.Sleep(pollDelayMs);
                    waited += pollDelayMs;
                }

                lock (parseLock)
                {
                    int bytestoread = serialport.BytesToRead;
                    if (bytestoread == 0) return;

                    byte[] readbytes = new byte[bytestoread];
                    int numberread = serialport.Read(readbytes, 0, bytestoread);
                    if (numberread == 0) return;

                    // add check for 0606 at the beginning of the message  ??????

                    try { Parse(readbytes); }
                    catch (Exception ex) { this.NotifyClient($"Parse error (PanelGent): {ex.Message}"); }
                }
            }
            catch (Exception ex)
            {
                this.NotifyClient("Serial read failed (adaptor removed?): " + ex.Message, false);
                try { serialport.Close(); } catch { }
            }
        }
        private void track_fault(int evnum)
        {
            if (!_activeFaults.Contains(evnum))
                _activeFaults.Add(evnum);
        }
        private void clear_tracked_faults()
        {
            this.NotifyClient("clear_tracked_faults: " + _activeFaults.Count + " faults in list", false);
            this.NotifyClient("Faults Cleared", false);
            if (serialsend(new byte[] { kzerobyte, kackbyte, kzerobyte, kackbyte }))
            {
                this.NotifyClient("ACK Sent: 00-06-00-06", false);
                foreach (int faultEvnum in _activeFaults)
                {
                    this.NotifyClient("Clearing evnum: " + faultEvnum, false);
                    int clearEvnum = faultEvnum & 0x7FFFFFFF;
                    CSAMXSingleton.CS.SendAlarmToAMX(clearEvnum, "", "Faults Cleared", "");
                }
                CSAMXSingleton.CS.FlushMessages();
                _activeFaults.Clear();
            }
        }

        private void track_fire(int evnum, bool isPanelLevel)
        {
            if (!_activeFires.Contains(evnum))
                _activeFires.Add(evnum);
            if (isPanelLevel)
                _panelInFire = true;
        }

        private void clear_tracked_fires()
        {
            this.NotifyClient("clear_tracked_fires: " + _activeFires.Count + " fires in list", false);
            foreach (int fireEvnum in _activeFires)
            {
                this.NotifyClient("Clearing fire evnum: " + fireEvnum, false);
                int clearEvnum = fireEvnum & 0x7FFFFFFF;
                CSAMXSingleton.CS.SendAlarmToAMX(clearEvnum, "", "Reset", "");
            }
            _activeFires.Clear();

            if (_panelInFire)
            {
                _panelInFire = false;
                // Legacy GENNetManager.bas:1776-1786 hardcodes giPanelNumber = 1 for
                // this cleanup; same convention as the Handshake panel-fault-count
                // path above (case 0/0).
                int evnum = CSAMXSingleton.CS.MakeInputNumber(1 + this.Offset, 0, 54, 15);
                this.NotifyClient("------------ Clear Panel in Fire --------------", false);
                CSAMXSingleton.CS.SendAlarmToAMX(evnum, "", "Panel or Panels In Fire Cleared", "");
            }
            CSAMXSingleton.CS.FlushMessages();
        }
    }
}
