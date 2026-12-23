#region usings
using System;
using System.IO.Ports;
using System.Text;
using System.Threading;
#endregion

namespace DraxTechnology.Panels
{

    internal class PanelMorleyMax : AbstractPanel
    {

        public string gsDeviceText = "";
        public string gsZoneText = "";
        public EnmDeviceType gDeviceType;

        public override string FakeString
        {
            get =>

                /* MorleyMax
            >IS0001C000000000000BE7\r
            >IE0220611450330000000BDD\r
            >IE0220611450330000000BDD\r
            >IE0220611450330000000BDD\r
            >IE0220611450330000000BDD\r
            >IE0102411527000100001S01030000000000"OFFICE P1?DEV ROOM ZONE 1"1A7\r*/

                ">IE0220611450330000000BDD\r";

        }
        public override string PanelVersion => "1.0.0.0";

        public PanelMorleyMax(string baselogfolder, string identifier) : base(baselogfolder, identifier, "MaxMan", "MAX")
        {
            if (!String.IsNullOrEmpty(identifier))
            {
                heartbeat_timer = new Timer(heartbeat_timer_callback, this.Identifier, 1000, kHeartbeatDelaySeconds * 1000);
            }
        }

        public override void Parse(byte[] buffer)
        {
            base.Parse(buffer);

            // Every complete frame in the buffer, in order, keeping any part-frame
            // for the next read. Before, only the first frame was handled and the
            // whole buffer cleared, so a frame arriving in the same read behind
            // another (a fire straight after a status message, say) was lost
            // without a trace; and a buffer starting with \r was never cleared.
            while (true)
            {
                byte[] ourmessage = this.buffer.ToArray();
                int foundat = Array.IndexOf(ourmessage, (byte)'\r');
                if (foundat < 0) return;
                this.buffer.RemoveRange(0, foundat + 1);

                // A \n left over from a \r\n ending belongs to no frame.
                int start = 0;
                while (start < foundat && (ourmessage[start] == '\n' || ourmessage[start] == ' ')) start++;
                if (start == foundat) continue;
                // The frame's bytes with its \r, as the IE field offsets and the
                // zone-text length below were written against.
                byte[] frame = new byte[foundat + 1 - start];
                Array.Copy(ourmessage, start, frame, 0, frame.Length);
                ParseFrame(frame);
            }
        }

        private void ParseFrame(byte[] ourmessage)
        {
            string strmsg = Encoding.UTF8.GetString(ourmessage, 0, ourmessage.Length - 1);
            if (!strmsg.StartsWith(">") || strmsg.Length < 3)
            {
                // Logged rather than dropped silently, so a trace shows everything
                // the panel sent, including anything not in the >XX form.
                this.NotifyClient("Received from Panel (not a >XX frame, ignored): " + strmsg, false);
                return;
            }
            string cmd = strmsg.Substring(1, 2);

            // In the log, not just the console, so a site log shows the raw frame
            // behind every event (the Apollo call point, 2026-12-23, could not be
            // traced from the log alone).
            this.NotifyClient("Received from Panel: " + strmsg, false);

            //
            if (cmd == "IS")
            {
                // SendFrame, not a SendChar loop: the char loop wrote outside
                // queueLock, so the heartbeat's >IQS could interleave with a
                // half-sent >IACK into one garbage frame — the exact failure
                // the SendFrame comment block in AbstractPanel documents from
                // the 2026-07-29 Inspire trace. Same bytes, sent atomically.
                SendFrame(">IACK\r");
                Console.WriteLine(DateTime.Now + ": >IACK Sent to Panel");
            }

            if (cmd == "IE")
            {
                string gsTextField = "";
                string gAlarmType = "";
                decimal giAddressNumber = 0;
                int panel = Convert.ToInt32(Encoding.UTF8.GetString(ourmessage, 4 - 1, 2));
                int eventcode = Convert.ToInt32(Encoding.UTF8.GetString(ourmessage, 6 - 1, 3));
                decimal dayofweek = Convert.ToDecimal(Encoding.UTF8.GetString(ourmessage, 9 - 1, 1));
                decimal hours = Convert.ToDecimal(Encoding.UTF8.GetString(ourmessage, 10 - 1, 2));
                decimal minutes = Convert.ToDecimal(Encoding.UTF8.GetString(ourmessage, 12 - 1, 2));
                decimal seconds = Convert.ToDecimal(Encoding.UTF8.GetString(ourmessage, 14 - 1, 2));
                int loop = Convert.ToInt32(Encoding.UTF8.GetString(ourmessage, 16 - 1, 2));
                decimal zone = 0;
                decimal.TryParse(Encoding.UTF8.GetString(ourmessage, 18 - 1, 5), out zone);

                string sensor = Encoding.UTF8.GetString(ourmessage, 23 - 1, 1);

                int address = 0;
                int.TryParse(
                    Encoding.UTF8.GetString(ourmessage, 24 - 1, 2),
                    System.Globalization.NumberStyles.HexNumber,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out address);

                giAddressNumber = address;

                int iDevicetype = 0;
                int.TryParse(Encoding.UTF8.GetString(ourmessage, 26 - 1, 2), out iDevicetype);

                bool on = true;

                gsDeviceText = "";
                GetDeviceTypeText(iDevicetype);
                gsZoneText = "";
                // > 44, not > 38: the count below is Length - 44, so frames
                // of 39-44 bytes produced a negative count and the throw lost
                // the whole event, not just its text.
                if (ourmessage.Length > 44)
                {
                    gsZoneText = Encoding.UTF8.GetString(ourmessage, 38, ourmessage.Length - 44);
                    gsZoneText = gsZoneText.Replace("�", Environment.NewLine);
                }

                //GetTextData(ourmessage,34);
                Console.WriteLine(DateTime.Now + ": " + "Event " + eventcode + " Zone " + zone + " Address " + address);
                switch ((enmEventType)eventcode)
                {
                    case enmEventType.Fire:
                        gsTextField = "Fire";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        gAlarmType = enmAlarmType.MAXFire.ToString();
                        break;

                    case enmEventType.TestFire:
                        gsTextField = "Test Fire";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        gAlarmType = enmAlarmType.MAXFire.ToString();
                        break;

                    case enmEventType.FireDisabled:
                        gsTextField = "Fire Disabled";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        gAlarmType = enmAlarmType.MAXTestModeFire.ToString();
                        break;

                    case enmEventType.NoReplyMissing:
                        gAlarmType = enmAlarmType.MAXFault.ToString();
                        gsTextField = "Device Missing";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.TypeMisMatch:
                        gAlarmType = enmAlarmType.MAXFault.ToString();
                        gsTextField = "Type Mismatch";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.PreAlarm:
                        gAlarmType = enmAlarmType.MAXPreAlarm.ToString();
                        gsTextField = "Pre Alarm";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.RemovedDisabled:
                        gAlarmType = enmAlarmType.MAXFault.ToString();
                        gsTextField = "Removed Under Disablement";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.FaultCleared:
                        gAlarmType = enmAlarmType.MAXFault.ToString();
                        gsTextField = "Fault Cleared";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.MissingCleared:
                        gAlarmType = enmAlarmType.MAXFault.ToString();
                        gsTextField = "Missing Cleared";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.SensorModuleFault:
                        gAlarmType = enmAlarmType.MAXFault.ToString();
                        gsTextField = "Sensor Fault";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.Deviceenabled:
                        Console.WriteLine(DateTime.Now + ": " + "Device " + address + " Enabled");
                        gAlarmType = enmAlarmType.MAXIsolate.ToString();
                        gsTextField = "Device " + address + " Enabled";
                        on = false;
                        break;

                    case enmEventType.Devicedisabled:
                        gAlarmType = enmAlarmType.MAXIsolate.ToString();
                        gsTextField = "Device " + address + " Disabled";
                        Console.WriteLine(DateTime.Now + ": " + "Device " + address + " Disabled");
                        break;

                    case enmEventType.SystemReset:
                        gsTextField = "Panel Reset";
                        giAddressNumber = 9;
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.ModuleLoadShortCircuit:
                        gAlarmType = enmAlarmType.MAXFault.ToString();
                        gsTextField = "Module Load Short Circuit";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.OutputModuleTestDeActivation:
                        gAlarmType = enmAlarmType.MAXOutputActivate.ToString();
                        gsTextField = "Module Activation";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.OutputModuleTestActivation:
                        gAlarmType = enmAlarmType.MAXOutputActivate.ToString();
                        gsTextField = "Module DeActivation";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.DuplicateAddress:
                        gAlarmType = enmAlarmType.MAXFault.ToString();
                        gsTextField = "Duplicate Address";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.AUXSet:
                        gAlarmType = enmAlarmType.MAXNonFireAlarm.ToString();
                        gsTextField = "AUX Set";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.AuxCleared:
                        gAlarmType = enmAlarmType.MAXNonFireAlarm.ToString();
                        gsTextField = "Aux Cleared";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.TechnicalAlarm:
                        gAlarmType = enmAlarmType.MAXNonFireAlarm.ToString();
                        gsTextField = "Technical Alarm";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.PowerSupplyFault:
                        gAlarmType = enmAlarmType.MAXFault.ToString();
                        gsTextField = "Power Supply Fault";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.LoopBoosterFault:
                        gAlarmType = enmAlarmType.MAXFault.ToString();
                        gsTextField = "Loop Booster Fault";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.ThermalAlarm:
                        gAlarmType = enmAlarmType.MAXNonFireAlarm.ToString();
                        giAddressNumber = 0;
                        gsTextField = "Thermal Alarm";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.EnableZone:
                        gAlarmType = enmAlarmType.MAXDisableZone.ToString();
                        gsTextField = "Entire Zone " + zone + " Enabled";
                        Console.WriteLine(DateTime.Now + ": " + "Entire Zone " + zone + " Enabled");
                        loop = (int)(zone / 255) + 1;
                        if (giAddressNumber >= 255)
                        {
                            giAddressNumber = (zone + 1) % 255;   // MH Change 20022024 to get around 255 mod 255 equals zero
                        }
                        else
                        {
                            giAddressNumber = zone % 255;
                        }
                        on = false;
                        break;

                    case enmEventType.DisableZone:
                        gAlarmType = enmAlarmType.MAXDisableZone.ToString();
                        Console.WriteLine(DateTime.Now + ": " + "Entire Zone " + zone + " Disabled");
                        gsTextField = "Entire Zone " + zone + " Disabled";
                        loop = (int)(zone / 255) + 1;
                        if (giAddressNumber >= 255)
                        {
                            giAddressNumber = (zone + 1) % 255;   // MH Change 20022024 to get around 255 mod 255 equals zero
                        }
                        else
                        {
                            giAddressNumber = zone % 255;
                        }
                        break;

                    case enmEventType.LIBCardLoopCPUFault:
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 41;
                        gsTextField = "LIB Card Loop CPU Fault";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.LIBCardLoopCPUPwrRestart:
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 42;
                        gsTextField = "LIB Card Loop CPU Power Restart";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.LIBCardLoopShortCircuit:
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 34;
                        gsTextField = "LIB Card Loop Short Circuit";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.LIBCardDeviceZeroPresent:
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 44;
                        gsTextField = "LIB Card Device Zero Present";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.LIBCardMissing:
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 45;
                        gsTextField = "LIB Card Missing";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.LIBCardLoopEndDriverFault:
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 46;
                        gsTextField = "LIB Card Loop End Driver Fault";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.LIBCardLoopSignalDegraded:
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 47;
                        gsTextField = "LIB Card Loop Signal Degraded";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.LIBCardROMChkSumErr:
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 48;
                        gsTextField = "LIB Card ROM Checksum Error";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.RS232LinkFault:
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 49;
                        gsTextField = "RS232 Link Fault";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.PSUChargerFault:
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 50;
                        gsTextField = "PSU Charger Fault";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.BatteryLowVoltage:
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 51;
                        gsTextField = "Battery Low Voltage";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.BatteryFailure:
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 52;
                        gsTextField = "Battery Failure";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.SoftwareFailure:
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 36;
                        gsTextField = "Software Failure";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.PanelKeyStuck:
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 40;
                        gsTextField = "Panel Key Stuck";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.AuxOutput1Fault:
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 37;
                        gsTextField = "Aux Output 1 Fault";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.AuxOutput2Fault:
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 38;
                        gsTextField = "Aux Output 2 Fault";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.NetworkZoneAssignIncorrect:
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 53;
                        gsTextField = "Network Zone Assign Incorrect";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.NetworkRefAssingIncorrect:
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 54;
                        gsTextField = "Network Ref Assign Incorrect";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.ID2NetworkZoneDup:
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 55;
                        gsTextField = "ID2 Net Zone Duplication";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.ID2NetworkStartUpFaultNetCardMissing:
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 56;
                        gsTextField = "ID2 Net Startup Fault NetCard Missing";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.ID2NetworkStartUpFaultNoACK:
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 57;
                        gsTextField = "ID2 Net Startup Fault No Ack";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.ID2NetworkStartUpFaultNoReply:
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 58;
                        gsTextField = "ID2 Net Startup Fault No Reply";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.ID2NetworkStartUpFaultJOINFail:
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 59;
                        gsTextField = "ID2 Net Startup Fault Join Fail";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.ID2NetworkRunTimeFault:
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 60;
                        gsTextField = "ID2 Net Run Time Fault";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.ID2ChannelLink1Fault:
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 61;
                        gsTextField = "ID2 Net Channel 1 Link Fault";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.ID2ChannelLink2Fault:
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 62;
                        gsTextField = "ID2 Net Channel 2 Link Fault";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.ID2FlashChecksumErr:
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 63;
                        gsTextField = "ID2 Net Flash checksum Error";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.ID2NetworkOverLoadTimeOut:
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 64;
                        gsTextField = "ID2 Net OverLoad Timeout";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.OverRideSounder:
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 65;
                        gsTextField = "Over-Ride Sounder/Investigation delay";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.InvestigateDelayExtended:
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 66;
                        gsTextField = "Investigation delay extended";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.RemoteFireOutPutTest:
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 67;
                        gsTextField = "Remote Fire Output Test";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.SignalledFaultatPanelInput1:
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 99;
                        gsTextField = "Signalled Fault at Panel Input 1";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.SignalledFaultatPanelInput2:
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 100;
                        gsTextField = "Signalled Fault at Panel Input 2";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.ExternalPSUFault:
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 102;
                        gsTextField = "External PSU Fault";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.TerminateTest:  // 130
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 96;
                        gsTextField = "End Zone " + zone + " Test";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.SilenceSounder:  // 131
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 10;
                        gsTextField = "Alarms Silenced";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.MuteBuzzer:  // 132
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 18;
                        gsTextField = "Internal Buzzer Muted";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.StartZoneTest:  // 135
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 96;
                        gsTextField = "Start Zone " + zone + " Test";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.Evacuate:  // 138
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 1;
                        gsTextField = "Evacuate";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.SysClockAdjust:  // 139
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 30;
                        gsTextField = "System Clock Adjust";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.EditChangesConfirmed:  // 140
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 31;
                        gsTextField = "Edited Changes Confirmed";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.CommsFail:  // 147
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 32;
                        gsTextField = "Comms Fail";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;


                    case enmEventType.ID2NetworkDupNode:  // 203
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 33;
                        gsTextField = "ID2 Net Duplicate Node";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.PowerFaultID2Booster:  // 204
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 35;
                        gsTextField = "Power Fault ID2 Booster";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.AccessLevel1:  // 205
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 76;
                        gsTextField = "Access Level 1";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.AccessLevel2:  // 206
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 77;
                        gsTextField = "Access Level 2";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.AccessLevel3:  // 207
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 78;
                        gsTextField = "Access Level 3";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.AccessLevel4:  // 208
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 79;
                        gsTextField = "Access Level 4";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.ControlOutputsEnabled1:  // 209
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 101;
                        gsTextField = "Control Outputs Enabled";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.ControlOutputsDisabled1:  // 210
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 101;
                        gsTextField = "Control Outputs Disabled";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.EntireZoneEnable:  // 228
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 97;
                        gsTextField = "Entire Zone Enable";
                        on = false;
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.EntireZoneDisable:  // 229
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 97;
                        gsTextField = "Entire Zone Disable";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.NetworkEntireZoneEnable:  // 230
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 93;
                        gsTextField = "Network Entire Zone Enable";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;

                    case enmEventType.NetworkEntireZoneDisable:  // 231
                        gAlarmType = enmAlarmType.MAXStatusEvent.ToString();
                        giAddressNumber = 93;
                        gsTextField = "Network Entire Zone Enable";
                        Console.WriteLine(DateTime.Now + ": " + gsTextField);
                        break;
                }

                int p1 = 0;
                int p2 = 0;
                int p3 = 0;
                int p4 = 0;
                int evnum = 0;

                try
                {
                    enmAlarmType enumValue = (enmAlarmType)Enum.Parse(typeof(enmAlarmType), gAlarmType);
                    p1 = (int)(enumValue);
                }
                catch (Exception ex)
                {
                    // Either a code the driver has no case for, or a case that sets no
                    // alarm type (System Reset, 129, as before).
                    string known = Enum.IsDefined(typeof(enmEventType), eventcode) ? ((enmEventType)eventcode).ToString() : "not a known event code";
                    this.NotifyClient($"Morley Max: event code {eventcode} ({known}) gave no alarm type (device type {iDevicetype}, loop {loop}, address {address}); sent to AMX with alarm type 0. {ex.Message}", false);
                    Console.WriteLine(DateTime.Now + ": " + $"Unexpected error: {ex.Message}");
                }

                p2 = panel;
                p2 = p2 + this.Offset;

                p3 = loop;
                p4 = Convert.ToInt32(giAddressNumber);

                evnum = CSAMXSingleton.CS.MakeInputNumber(p2, p3, p4, p1, on);
                if (p1 == (int)enmPRLAlarmType.Isolate)  // If Disable Device neeed to also send another event to AMX to increase the Isolation count
                {
                    send_response_amx_disable(evnum, gsTextField, gsDeviceText, gsZoneText, on);
                }
                send_response_amx_and_serial(evnum, gsTextField, gsDeviceText, gsZoneText);
            }
        }
        private void send_response_amx_and_serial(int evnum, string message1, string message2, string message3 = "")
        {
            string friendlymessage = message2 + (message3.Length > 0 ? (" " + message3) : "");

            // Signal the event back to the main service, so that it can be logged
            this.NotifyClient(friendlymessage, false);

            CSAMXSingleton.CS.SendAlarmToAMX(evnum, message1, message2, message3);
            CSAMXSingleton.CS.FlushMessages();

            // SendFrame, not a SendChar loop — see the IS-ack comment in Parse.
            SendFrame(">IACK\r");

            Console.WriteLine(DateTime.Now + ": >IACK Sent to Panel");
        }
        public void GetDeviceTypeText(int piDeviceType)
        {
            gsDeviceText = "";

            try
            {
                switch (piDeviceType)
                {
                    case 0:
                        gDeviceType = EnmDeviceType.DeviceNotDefined;
                        gsDeviceText = "Device Not Defined";
                        break;
                    case 1:
                        gDeviceType = EnmDeviceType.HeatThermal;
                        gsDeviceText = "Heat Thermal";
                        break;
                    case 2:
                        gDeviceType = EnmDeviceType.Ionisation;
                        gsDeviceText = "CLIP Ionisation";
                        break;
                    case 3:
                        gDeviceType = EnmDeviceType.Optical;
                        gsDeviceText = "CLIP Optical (Photoelectric)";
                        break;
                    case 4:
                        gDeviceType = EnmDeviceType.Reserved1;
                        gsDeviceText = "4 Reserved";
                        break;
                    case 5:
                        gDeviceType = EnmDeviceType.CallPointManual;
                        gsDeviceText = "CLIP Manual Call Point (MCP)";
                        break;
                    case 6:
                        gDeviceType = EnmDeviceType.GeneralControlOutput;
                        gsDeviceText = "CLIP General Control Output";
                        break;
                    case 7:
                        gDeviceType = EnmDeviceType.GeneralMonitoredInput;
                        gsDeviceText = "CLIP General Monitored Input";
                        break;
                    case 8:
                        gDeviceType = EnmDeviceType.SprinklerSystemMonitor;
                        gsDeviceText = "Sprinkler System Monitor";
                        break;
                    case 9:
                        gDeviceType = EnmDeviceType.VIEWSensor;
                        gsDeviceText = "CLIP View Sensor";
                        break;
                    case 10:
                        gDeviceType = EnmDeviceType.ConventionalZoneMonitorCDI;
                        gsDeviceText = "Conventional Zone Monitor CDI";
                        break;
                    case 11:
                        gDeviceType = EnmDeviceType.SounderOutput;
                        gsDeviceText = "Sounder Output";
                        break;
                    case 12:
                        gDeviceType = EnmDeviceType.AUXILIARYModule;
                        gsDeviceText = "Auxiliary Module";
                        break;
                    case 13:
                        gDeviceType = EnmDeviceType.ConventionalZoneMonitorZMXM512;
                        gsDeviceText = "Conventional Zone Monitor ZMX/M512";
                        break;
                    case 14:
                        gDeviceType = EnmDeviceType.AdvancedMULTISensor;
                        gsDeviceText = "Advanced Multi Sensor";
                        break;
                    case 15:
                        gDeviceType = EnmDeviceType.Reserved2;
                        gsDeviceText = "15 Reserved";
                        break;
                    case 16:
                        gDeviceType = EnmDeviceType.Reserved3;
                        gsDeviceText = "16 Reserved";
                        break;
                    case 17:
                        gDeviceType = EnmDeviceType.GASSensorInterface;
                        gsDeviceText = "Gas Sensor Interface";
                        break;
                    case 18:
                        gDeviceType = EnmDeviceType.LoopBoosterModule;
                        gsDeviceText = "Loop Booster Module";
                        break;
                    case 19:
                        gDeviceType = EnmDeviceType.SMART4Sensor;
                        gsDeviceText = "SMART 4 Sensor (COPTIR)";
                        break;
                    case 20:
                        gDeviceType = EnmDeviceType.SMART3Sensor;
                        gsDeviceText = "SMART 3 Sensor (PTIR)";
                        break;
                    default:
                        gDeviceType = EnmDeviceType.Unknown;
                        gsDeviceText = "";
                        break;
                }
            }
            catch (Exception)
            { }
        }

        protected override void heartbeat_timer_callback(object sender)
        {

            base.heartbeat_timer_callback(sender);

            serialsend(">IQS\r");
        }

        public override void StartUp(int fakemode)
        {
            int setttingbaudrate = base.GetSetting<int>(ksettingsetupsection, "BaudRate");
            string settingparity = base.GetSetting<string>(ksettingsetupsection, "Parity");
            int settingdatabits = base.GetSetting<int>(ksettingsetupsection, "DataBits");
            int settingstopbits = base.GetSetting<int>(ksettingsetupsection, "StopBits");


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
            catch (Exception)

            {
                base.NotifyClient("Failed To Open " + serialport.PortName, false);
            }

            if (serialport.IsOpen)
            {
                serialport.DiscardInBuffer();
                serialport.DiscardOutBuffer();
            }
        }

        public override void Evacuate(string passedvalues)
        {
            Console.WriteLine(DateTime.Now + ": " + "GOT EVACUATE PLEASE SEND TO SERIAL PORT TO RAISE ALARM");
        }
        public override void Alert(string passedvalues)
        {
            Console.WriteLine(DateTime.Now + ": " + "GOT ALERT PLEASE SEND TO SERIAL PORT TO RAISE ALARM");
        }
        public override void EvacuateNetwork(string passedvalues)
        {
            Console.WriteLine(DateTime.Now + ": " + "GOT EVACUATE NETWORK PLEASE SEND TO SERIAL PORT TO RAISE ALARM");
        }
        public override void Silence(string passedvalues)
        {
            send_message(ActionType.kSILENCE, passedvalues);
        }
        public override void MuteBuzzers(string passedvalues)
        {
            send_message(ActionType.kMUTEBUZZERS, passedvalues);
        }
        public override void Reset(string passedvalues)
        {
            send_message(ActionType.kRESET, passedvalues);
        }
        public override void DisableDevice(string passedvalues)
        {
            send_message(ActionType.kDISABLEDEVICE, passedvalues);
        }
        public override void EnableDevice(string passedvalues)
        {
            send_message(ActionType.kENABLEDEVICE, passedvalues);
        }
        public override void DisableZone(string passedvalues)
        {
            send_message(ActionType.kDISABLEZONE, passedvalues);
        }
        public override void EnableZone(string passedvalues)
        {
            send_message(ActionType.kENABLEZONE, passedvalues);
        }
        public override void Analogue(string passedvalues)
        {
            throw new NotImplementedException();
        }

        public virtual void send_message(ActionType action, string passedvalues)
        {
            ParsePassedValues(passedvalues, out int node, out int loop, out int zone, out int device);

            string loopStr = loop.ToString("D2"); // Pads with leading zeros to 2 digits
            string zoneStr = zone.ToString("D5"); // Pads with leading zeros to 5 digits

            DateTime now = DateTime.Now;

            int iDayOfWeek = (int)now.DayOfWeek; // Sunday = 0, Monday = 1, etc.
            iDayOfWeek++;

            int sHour = now.Hour;
            int sMinute = now.Minute;
            int sSecond = now.Second;

            int sYear = int.Parse(now.ToString("yy"));   // Two-digit year
            int sMonth = int.Parse(now.ToString("MM"));  // Two-digit month
            int sDate = int.Parse(now.ToString("dd"));   // Two-digit day

            string message = "";

            if (action == ActionType.kRESET)
            {
                message = "IE" +
                 node.ToString("D2") +
                 "129" +
                 iDayOfWeek +
                 sHour.ToString("D2") +
                 sMinute.ToString("D2") +
                 sSecond.ToString("D2") +
                 loop.ToString("D2") +
                 zone.ToString("D5");
            }

            // Silence (131) and Mute Buzzers (132) were missing, so both sent an
            // empty frame.  Codes as Inspire / Notifier and this panel's own event
            // list (132 = MuteBuzzer); not yet tried on a Max (Mike, 2026-12-08).
            if (action == ActionType.kSILENCE || action == ActionType.kMUTEBUZZERS)
            {
                message = "IE" +
                 node.ToString("D2") +
                 (action == ActionType.kSILENCE ? "131" : "132") +
                 iDayOfWeek +
                 sHour.ToString("D2") +
                 sMinute.ToString("D2") +
                 sSecond.ToString("D2") +
                 loop.ToString("D2") +
                 zone.ToString("D5");
            }

            if (action == ActionType.kRESETNETWORK)
            {
                message = "IE00129" +
                 iDayOfWeek +
                 sHour.ToString("D2") +
                 sMinute.ToString("D2") +
                 sSecond.ToString("D2") +
                 loop.ToString("D2") +
                 zone.ToString("D5");
            }
            if (action == ActionType.kDISABLEDEVICE)
            {
                message = "IE" +
                 node.ToString("D2") +
                 "024" +
                 iDayOfWeek +
                 sHour.ToString("D2") +
                 sMinute.ToString("D2") +
                 sSecond.ToString("D2") +
                 loop.ToString("D2") +
                 zone.ToString("D5") +
                 "S" +
                 device.ToString("D2") +
                 "00";
            }

            if (action == ActionType.kENABLEDEVICE)
            {
                message = "IE" +
                 node.ToString("D2") +
                 "023" +
                 iDayOfWeek +
                 sHour.ToString("D2") +
                 sMinute.ToString("D2") +
                 sSecond.ToString("D2") +
                 loop.ToString("D2") +
                 zone.ToString("D5") +
                 "S" +
                 device.ToString("D2") +
                 "00";
            }

            if (action == ActionType.kDISABLEMODULE)
            {
                message = "IE" +
                 node.ToString("D2") +
                 "024" +
                 iDayOfWeek +
                 sHour.ToString("D2") +
                 sMinute.ToString("D2") +
                 sSecond.ToString("D2") +
                 loop.ToString("D2") +
                 zone.ToString("D5") +
                 "M" +
                 device.ToString("D2") +
                 "00";
            }

            if (action == ActionType.kENABLEMODULE)
            {
                message = "IE" +
                 node.ToString("D2") +
                 "023" +
                 iDayOfWeek +
                 sHour.ToString("D2") +
                 sMinute.ToString("D2") +
                 sSecond.ToString("D2") +
                 loop.ToString("D2") +
                 zone.ToString("D5") +
                 "M" +
                 device.ToString("D2") +
                 "00";
            }

            if (action == ActionType.kDISABLEZONE)
            {
                message = "IE00" +
                 "137" +
                 iDayOfWeek +
                 sHour.ToString("D2") +
                 sMinute.ToString("D2") +
                 sSecond.ToString("D2") +
                 "00" +
                 zone.ToString("D5");
            }

            if (action == ActionType.kENABLEZONE)
            {
                message = "IE00" +
                 "136" +
                 iDayOfWeek +
                 sHour.ToString("D2") +
                 sMinute.ToString("D2") +
                 sSecond.ToString("D2") +
                 "00" +
                 zone.ToString("D5");
            }

            if (message.Length == 0)
            {
                this.NotifyClient($"Morley Max: {action} isn't sent to this panel; nothing sent.");
                return;
            }

            string sChecksum = CreateMAXChecksum(message);

            serialsend(">" + message + sChecksum + "\r");

            Console.WriteLine(DateTime.Now + ": " + ">" + message + sChecksum + " Sent to panel");
        }

        public string CreateMAXChecksum(string myString)
        {
            int checksum = 0;

            for (int n = 0; n < myString.Length; n++)
            {
                int i = (int)myString[n];
                i = i ^ (checksum / 256);
                int j = i / 16;
                i = i ^ j;
                j = (i * 16) % 65536;
                j = j ^ checksum;
                int k = ((i / 8) ^ (j & 255)) % 256;
                j = i * 32;
                i = (i ^ j) % 256;
                checksum = (i & 255) + ((k * 256) % 65536);
            }

            // Convert to hex and pad with leading zeros to 4 characters
            string hexChecksum = checksum.ToString("X");
            return hexChecksum.PadLeft(4, '0');
        }
    }
}
