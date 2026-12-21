#region usings
using System;
using System.Collections.Generic;
using System.Configuration;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.IO.Ports;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using CryptoModule;
using DraxTechnology.Panels;
#endregion

namespace DraxTechnology
{
    #region enums
    public enum ActionType
    {
        kEVACTUATE,
        kEVACTUATENETWORK,
        kALERT,
        kRESET,
        kRESETNETWORK,
        kSILENCE,
        kMUTEBUZZERS,
        kDISABLEDEVICE,
        kENABLEDEVICE,
        kDISABLEMODULE,
        kENABLEMODULE,
        kDISABLEZONE,
        kENABLEZONE,
        KANALOGUEDATA,
        KHandShake
    }
    public enum NwmData
    {
        Blank = 0,
        AlarmToAmx = 1,
        IsolationToAmx = 2,
        IsolationToNwm = 3,
        OutputControlToNwm = 4,
        SounderIsolationToNwm = 5,
        ControlIsolationToNwm = 6,
        SounderControlToNwm = 7,
        ControlControlToNwm = 8,
        MessageForSystemHistoryToAmx = 9,
        NWMErrorToAmx = 10,
        GeneralControlToNwm = 11,
        EvacuateToNwm = 12,
        AlertToNwm = 13,
        SilenceToNwm = 14,
        ResetToNwm = 15,
        BuzzerMuteToNwm = 16,
        ForceEVMAttrToAmx = 17,
        EventOutputToNwm = 18,
        StartTestToNwm = 19,
        endTestToNwm = 20,
        ZoneIsolateToNwm = 110,
        ZoneEnableToNwm = 111
    }
    public enum enmEventType
    {
        Fire = 1,
        FireDisabled = 2,
        TestFire = 3,
        NoReplyMissing = 5,
        TypeMisMatch = 6,
        SensorModuleFault = 8,
        PreAlarm = 10,
        RemovedDisabled = 13,
        FaultCleared = 20,
        MissingCleared = 21,
        Deviceenabled = 23,
        Devicedisabled = 24,
        ModuleLoadShortCircuit = 33,
        OutputModuleTestActivation = 34,
        OutputModuleTestDeActivation = 35,
        DuplicateAddress = 36,
        AUXSet = 37,
        AuxCleared = 38,
        TechnicalAlarm = 44,
        PowerSupplyFault = 45,
        LoopBoosterFault = 48,
        ThermalAlarm = 50,
        SystemReset = 129,
        TerminateTest = 130,
        SilenceSounder = 131,
        MuteBuzzer = 132,
        StartZoneTest = 135,
        EnableZone = 136,
        DisableZone = 137,
        Evacuate = 138,
        SysClockAdjust = 139,
        EditChangesConfirmed = 140,
        SuspectedLoopBreak = 143,
        PowerRestart = 146,
        CommsFail = 147,
        LossOfLoop = 148,
        LossPartLoop = 149,
        EndBFaultLoop = 150,
        NetworkGeneralReset = 153,
        NetworkSilenceSounders = 154,
        NetworkGeneralMuteSounder = 155,
        NetworkDisabled = 156,
        ReSoundSounder = 157,
        SounderDisabled = 159,
        RemoteFireOutputDisabled = 160,
        MuteInternalBuzzer = 161,
        ControlOutputsDisabled = 162,
        OverRideSounder = 163,
        RemoteFireOutputActivated = 165,
        ControlOutputsEnabled = 166,
        InvestigateDelayExtended = 167,
        RemoteFireOutputEnabled = 168,
        SounderEnabled = 169,
        SounderImmediateMode = 170,
        SounderDelayMode = 171,
        SystemDayMode = 172,
        SystemNightMode = 173,
        RemoteFireOutPutTest = 176,
        SounderRelayCircuitDisabled = 181,
        FireRelayDisabled = 182,
        FaultRelayDisabled = 183,
        SounderRelayCircuitEnabled = 184,
        FireRelayEnabled = 185,
        FaultRelayEnabled = 186,
        NetworkZoneInTestMode = 191,
        NetworkZoneInEnabled = 192,
        NetworkZoneInDisabled = 193,
        NetworkZoneInTest = 194,
        NetworkEnableZone = 195,
        NetworkDisableZone = 196,
        NetworkSoundersEnabled = 197,
        NetworkSoundersDisabled = 198,
        NetworkZoneInFault = 199,
        ZoneInFault = 200,
        ID2NetworkDupNode = 203,
        PowerFaultID2Booster = 204,
        AccessLevel1 = 205,
        AccessLevel2 = 206,
        AccessLevel3 = 207,
        AccessLevel4 = 208,
        ControlOutputsEnabled1 = 209,
        ControlOutputsDisabled1 = 210,
        EntireZoneEnable = 228,
        EntireZoneDisable = 229,
        NetworkEntireZoneEnable = 230,
        NetworkEntireZoneDisable = 231,
        LIBCardLoopCPUFault = 257,
        LIBCardLoopCPUPwrRestart = 261,
        LIBCardLoopShortCircuit = 265,
        LIBCardDeviceZeroPresent = 269,
        LIBCardMissing = 273,
        LIBCardLoopEndDriverFault = 277,
        LIBCardLoopSignalDegraded = 281,
        LIBCardROMChkSumErr = 285,
        RS232LinkFault = 288,
        MainsPSUFault = 289,
        PSUChargerFault = 290,
        BatteryLowVoltage = 291,
        BatteryFailure = 292,
        SoftwareFailure = 302,
        SounderCircuit1ShortFault = 306,
        SounderCircuit2ShortFault = 307,
        SounderCircuit1OpenFault = 308,
        SounderCircuit2OpenFault = 309,
        SounderCircuit1RelayFault = 310,
        SounderCircuit2RelayFault = 311,
        EarthFault = 312,
        SounderCircuit3ShortFault = 313,
        SounderCircuit4ShortFault = 314,
        SounderCircuit3OpenFault = 315,
        SounderCircuit4OpenFault = 316,
        SounderCircuit3RelayFault = 317,
        SounderCircuit4RelayFault = 318,
        PanelKeyStuck = 319,
        AuxOutput1Fault = 324,
        AuxOutput2Fault = 325,
        NetworkZoneAssignIncorrect = 347,
        NetworkRefAssingIncorrect = 348,
        ID2NetworkZoneDup = 350,
        ID2NetworkStartUpFaultNetCardMissing = 355,
        ID2NetworkStartUpFaultNoACK = 356,
        ID2NetworkStartUpFaultNoReply = 358,
        ID2NetworkStartUpFaultJOINFail = 360,
        ID2NetworkRunTimeFault = 361,
        ID2ChannelLink1Fault = 362,
        ID2ChannelLink2Fault = 363,
        ID2FlashChecksumErr = 364,
        ID2NetworkOverLoadTimeOut = 365,
        SignalledFaultatPanelInput1 = 395,
        SignalledFaultatPanelInput2 = 396,
        ExternalPSUFault = 332,

        ID2netMessageDeliverFailure = 400,
        WalkTestSoundersStart = 401,
        WalkTestNoSoundersStart = 402,
        WalkTestAutoReset = 403,
        WalkTestEnd = 404,
        MainsBrownOut = 405,
        PSUModuleFault = 406,
        AuxSupplyFault = 407,
        MemoryLockOpen = 408,
        DisableLocalInputs = 409,
        EnableLocalInputs = 410,
        PCEvent1 = 411,
        PCEvent2 = 412,
        PCEvent3 = 413,
        PCEvent4 = 414,
        PCEvent5 = 415,
        PCEvent6 = 416,
        PCEvent7 = 417,
        PCEvent8 = 418,
        BatteryWiringFault = 419,
        PerformanceCardReadFault = 420,
        AuxillarySupplyDisconnected = 421,
        LEDCardMissingFFault = 422,
        NetworkPanelMissing = 423,
        MaximumLoopsExceeded = 424,
        LEDCardAddedFault = 425,
        RemoteLinkNoReply = 426,
        PanelStatusMismatch = 427,
        ConfigStatusMismatch = 428,
        GeneralNonDeviceFaultatRemotePanel = 429,
        NewAuxillarySUpply = 430,
        AllClearMessage = 431,
        StartSystemTest = 432,
        StopSystemTest = 433,
        SystemIOCardMissingFault = 434,
        SystemIOCardAddedFault = 435,
        SystemIOCardVersionMismatch = 436,
        SystemIOCardRestart = 437,
        SystemIOCardCommsFaul = 438,
        FATFBFCommsFailureFault = 439,
        FATFBFMissingFault = 440,
        RemoteFireOutputTestEnd= 441,
        SSTDeviceTestStart = 442,
        SSTDeviceTestEnd = 443,
        ActivateRemoteFireOutput = 444,
        ActivateSSTDevices = 445,
        SuppressInternalBuzzer = 446,
        EnableInternalBuzzer = 447

    }
    public enum enmAlarmType
    {
        MAXFire = 0,
        MAXNonFireAlarm = 1,
        MAXPreAlarm = 2,
        MAXIsolate = 4,
        MAXTestModeFire = 6,
        MAXFault = 8,
        MAXOutputActivate = 9,
        MAXDeviceTestMode = 10,
        MAXDisableZone = 11,
        MAXStatusEvent = 15,
        MAXUnknown = 15
    }
    public enum enmNotEventType
    {
        Fire = 1,
        FireDisabled = 2,
        TestFire = 3,
        NoReplyMissing = 5,
        TypeMisMatch = 6,
        SensorModuleFault = 8,
        PreAlarm = 10,
        RemovedDisabled = 13,
        FireCleared = 19,
        FaultCleared = 20,
        MissingCleared = 21,
        Deviceenabled = 23,
        Devicedisabled = 24,
        ModuleLoadShortCircuit = 33,
        OutputModuleTestActivation = 34,
        OutputModuleTestDeActivation = 35,
        DuplicateAddress = 36,
        AUXSet = 37,
        AuxCleared = 38,
        TechnicalAlarm = 44,
        PowerSupplyFault = 45,
        LoopBoosterFault = 48,
        ThermalAlarm = 50,
        SystemReset = 129,
        TerminateTest = 130,
        SilenceSounder = 131,
        MuteBuzzer = 132,
        StartZoneTest = 135,
        EnableZone = 136,
        DisableZone = 137,
        Evacuate = 138,
        SysClockAdjust = 139,
        EditChangesConfirmed = 140,
        SuspectedLoopBreak = 143,
        PowerRestart = 146,
        CommsFail = 147,
        LossOfLoop = 148,
        LossPartLoop = 149,
        EndBFaultLoop = 150,
        NetworkGeneralReset = 153,
        NetworkSilenceSounders = 154,
        NetworkGeneralMuteSounder = 155,
        NetworkDisabled = 156,
        ReSoundSounder = 157,
        SounderDisabled = 159,
        RemoteFireOutputDisabled = 160,
        MuteInternalBuzzer = 161,
        ControlOutputsDisabled = 162,
        OverRideSounder = 163,
        RemoteFireOutputActivated = 165,
        ControlOutputsEnabled = 166,
        InvestigateDelayExtended = 167,
        RemoteFireOutputEnabled = 168,
        SounderEnabled = 169,
        SounderImmediateMode = 170,
        SounderDelayMode = 171,
        SystemDayMode = 172,
        SystemNightMode = 173,
        RemoteFireOutPutTest = 176,
        SounderRelayCircuitDisabled = 181,
        FireRelayDisabled = 182,
        FaultRelayDisabled = 183,
        SounderRelayCircuitEnabled = 184,
        FireRelayEnabled = 185,
        FaultRelayEnabled = 186,
        NetworkZoneInTestMode = 191,
        NetworkZoneInEnabled = 192,
        NetworkZoneInDisabled = 193,
        NetworkZoneInTest = 194,
        NetworkEnableZone = 195,
        NetworkDisableZone = 196,
        NetworkSoundersEnabled = 197,
        NetworkSoundersDisabled = 198,
        NetworkZoneInFault = 199,
        ZoneInFault = 200,
        ID2NetworkDupNode = 203,
        PowerFaultID2Booster = 204,
        AccessLevel1 = 205,
        AccessLevel2 = 206,
        AccessLevel3 = 207,
        AccessLevel4 = 208,
        ControlOutputsEnabled1 = 209,
        ControlOutputsDisabled1 = 210,
        EntireZoneEnable = 228,
        EntireZoneDisable = 229,
        NetworkEntireZoneEnable = 230,
        NetworkEntireZoneDisable = 231,
        LIBCardLoopCPUFault = 257,
        LIBCardLoopCPUPwrRestart = 261,
        LIBCardLoopShortCircuit = 265,
        LIBCardDeviceZeroPresent = 269,
        LIBCardMissing = 273,
        LIBCardLoopEndDriverFault = 277,
        LIBCardLoopSignalDegraded = 281,
        LIBCardROMChkSumErr = 285,
        RS232LinkFault = 288,
        MainsPSUFault = 289,
        PSUChargerFault = 290,
        BatteryLowVoltage = 291,
        BatteryFailure = 292,
        SoftwareFailure = 302,
        // 099-048 3.5.2 lists 306-311 with circuits 2-then-1, opposite to the
        // ordering here. NOTNetManager.bas and PRLNetManager.bas both use
        // 1-then-2, and the document contradicts its own circuit 3/4 block
        // (313-318, natural order) - the document is taken as the typo. Checked
        // 2026-07-24; do not "fix" these against the document.
        SounderCircuit1ShortFault = 306,
        SounderCircuit2ShortFault = 307,
        SounderCircuit1OpenFault = 308,
        SounderCircuit2OpenFault = 309,
        SounderCircuit1RelayFault = 310,
        SounderCircuit2RelayFault = 311,
        EarthFault = 312,
        SounderCircuit3ShortFault = 313,
        SounderCircuit4ShortFault = 314,
        SounderCircuit3OpenFault = 315,
        SounderCircuit4OpenFault = 316,
        SounderCircuit3RelayFault = 317,
        SounderCircuit4RelayFault = 318,
        PanelKeyStuck = 319,
        AuxOutput1Fault = 324,
        AuxOutput2Fault = 325,
        NetworkZoneAssignIncorrect = 347,
        NetworkRefAssingIncorrect = 348,
        ID2NetworkZoneDup = 350,
        ID2NetworkStartUpFaultNetCardMissing = 355,
        ID2NetworkStartUpFaultNoACK = 356,
        ID2NetworkStartUpFaultNoReply = 358,
        ID2NetworkStartUpFaultJOINFail = 360,
        ID2NetworkRunTimeFault = 361,
        ID2ChannelLink1Fault = 362,
        ID2ChannelLink2Fault = 363,
        ID2FlashChecksumErr = 364,
        ID2NetworkOverLoadTimeOut = 365,
        SignalledFaultatPanelInput1 = 395,
        SignalledFaultatPanelInput2 = 396,
        ExternalPSUFault = 332,

        // Sub-400 gaps filled from 099-048 section 3.5.2 pages 69-73
        // (added 2026-07-24; reserved / not-implemented / device-event
        // ranges deliberately omitted).
        AllViewSensorsReplacedOnLoop = 133,
        PasscodeWarning = 134,
        ControlMatrixEntryCreated = 141,
        ControlMatrixEntryDeleted = 142,
        EditedChangesCancelled = 144,
        TestActivationSounderRelayCircuit = 145,
        NetworkStationNameChanged = 151,
        NetworkConfigurationChanged = 152,
        RemoteInitiatedTestZone = 158,
        InvestigationDelayExtendedCircuit = 164,
        PanelMainCoverRemoved = 174,
        PanelMainCoverReplaced = 175,
        RemoteFireOutputDeactivated = 177,
        FireControlDevicesDisabled = 179,
        FireControlDevicesEnabled = 180,
        SSTDevicesDisabled = 187,
        SSTDevicesEnabled = 188,
        PanelExpansionCoverRemoved = 189,
        PanelExpansionCoverReplaced = 190,
        RepeaterCommsFail = 201,
        TestDeactivationSounderRelayCircuit = 202,
        AllSoundersTestedOnLoop = 215,
        BackupFireLineActivated = 235,
        SectorAssignmentError = 236,
        PanelAskedToSuspendUnsolicited = 246,
        PanelAskedToResumeUnsolicited = 247,
        MainCPUWatchdogOperated = 296,
        CPUEPROMChecksumError = 297,
        CPUE2PROMMemoryWriteError = 298,
        CPUFlashMemoryChecksumError = 299,
        PrinterFault = 300,
        CPUFlashMemoryWriteError = 301,
        CPUDisplayHardwareFault = 303,
        BaseboardExpansionHardwareFault = 304,
        CPUWatchdogTimerFault = 305,
        CPUWatchdogNotEnabled = 320,
        ClockSetToAfterAD2099 = 321,
        CPUClockMonitorFailure = 322,
        CPUIllegalInstruction = 323,
        PSUFaultCrowbarActive = 326,
        ConfigurationNeedsExpansionCard = 327,
        ConfigurationNeedsRS485Card = 328,
        ConfigurationNeedsRS232Card = 329,
        CommsCardDisplaced = 330,
        PoweredOffDueToLowBattery = 331,
        ExternalPSUDualTXPathFault = 333,
        ExternalPSULowSystemVoltage = 334,
        ELIBCardMissingOrFault = 335,
        ELIBFlashMemoryWriteFail = 339,
        ELIBDataDownloadFailed = 343,
        MainCPUWatchdogOperatedCOP = 349,
        IncompatibleLIBCardInstalled = 351,
        IncompatibleLoopDeviceAndLIB = 366,
        PowerSupplySecondaryBackupFault = 369,
        IncompatiblePanelNetworkZones = 370,
        ID2netPrimaryCPUFault = 371,
        ID2netSecondaryCPUFault = 372,
        ID2netPartialOpenShortCircuitFault = 373,
        ID2netPhaseReversalFault = 374,
        ID2netChannelInversionFault = 375,
        IncompatibleBaudRateCombination = 376,
        SounderCircuitsCPUFault = 377,
        ExtinguishingSystemExternalFault = 378,
        ExtinguishingSystemTXPathFault = 379,
        TooManyCLIPAddresses = 380,
        OPALAutoConfigIncomplete = 381,
        SensorAtAddressOutOfRange = 382,
        ModuleAtAddressOutOfRange = 386,

        // 400+ block from 099-048 section 3.5.2 pages 74 (protocol version
        // 0012 generation; the Inspire emits these). Names match the
        // enmEventType copy added 2026-07-24.
        ID2netMessageDeliverFailure = 400,
        WalkTestSoundersStart = 401,
        WalkTestNoSoundersStart = 402,
        WalkTestAutoReset = 403,
        WalkTestEnd = 404,
        MainsBrownOut = 405,
        PSUModuleFault = 406,
        AuxSupplyFault = 407,
        MemoryLockOpen = 408,
        DisableLocalInputs = 409,
        EnableLocalInputs = 410,
        PCEvent1 = 411,
        PCEvent2 = 412,
        PCEvent3 = 413,
        PCEvent4 = 414,
        PCEvent5 = 415,
        PCEvent6 = 416,
        PCEvent7 = 417,
        PCEvent8 = 418,
        BatteryWiringFault = 419,
        PerformanceCardReadFault = 420,
        AuxillarySupplyDisconnected = 421,
        LEDCardMissingFFault = 422,
        NetworkPanelMissing = 423,
        MaximumLoopsExceeded = 424,
        LEDCardAddedFault = 425,
        RemoteLinkNoReply = 426,
        PanelStatusMismatch = 427,
        ConfigStatusMismatch = 428,
        GeneralNonDeviceFaultatRemotePanel = 429,
        NewAuxillarySUpply = 430,
        AllClearMessage = 431,
        StartSystemTest = 432,
        StopSystemTest = 433,
        SystemIOCardMissingFault = 434,
        SystemIOCardAddedFault = 435,
        SystemIOCardVersionMismatch = 436,
        SystemIOCardRestart = 437,
        SystemIOCardCommsFaul = 438,
        FATFBFCommsFailureFault = 439,
        FATFBFMissingFault = 440,
        RemoteFireOutputTestEnd = 441,
        SSTDeviceTestStart = 442,
        SSTDeviceTestEnd = 443,
        ActivateRemoteFireOutput = 444,
        ActivateSSTDevices = 445,
        SuppressInternalBuzzer = 446,
        EnableInternalBuzzer = 447
    }
    public enum enmPRLEventType
    {
        Fire = 1,
        FireDisabled = 2,
        TestFire = 3,
        NoReplyMissing = 5,
        TypeMisMatch = 6,
        SensorModuleFault = 8,
        PreAlarm = 10,
        RemovedDisabled = 13,
        FireCleared = 19,
        FaultCleared = 20,
        MissingCleared = 21,
        Deviceenabled = 23,
        Devicedisabled = 24,
        ModuleLoadShortCircuit = 33,
        OutputModuleTestActivation = 34,
        OutputModuleTestDeActivation = 35,
        DuplicateAddress = 36,
        AUXSet = 37,
        AuxCleared = 38,
        TechnicalAlarm = 44,
        PowerSupplyFault = 45,
        LoopBoosterFault = 48,
        ThermalAlarm = 50,
        SystemReset = 129,
        TerminateTest = 130,
        SilenceSounder = 131,
        MuteBuzzer = 132,
        StartZoneTest = 135,
        EnableZone = 136,
        DisableZone = 137,
        Evacuate = 138,
        SysClockAdjust = 139,
        EditChangesConfirmed = 140,
        SuspectedLoopBreak = 143,
        PowerRestart = 146,
        CommsFail = 147,
        LossOfLoop = 148,
        LossPartLoop = 149,
        EndBFaultLoop = 150,
        NetworkGeneralReset = 153,
        NetworkSilenceSounders = 154,
        NetworkGeneralMuteSounder = 155,
        NetworkDisabled = 156,
        ReSoundSounder = 157,
        SounderDisabled = 159,
        RemoteFireOutputDisabled = 160,
        MuteInternalBuzzer = 161,
        ControlOutputsDisabled = 162,
        OverRideSounder = 163,
        RemoteFireOutputActivated = 165,
        ControlOutputsEnabled = 166,
        InvestigateDelayExtended = 167,
        RemoteFireOutputEnabled = 168,
        SounderEnabled = 169,
        SounderImmediateMode = 170,
        SounderDelayMode = 171,
        SystemDayMode = 172,
        SystemNightMode = 173,
        RemoteFireOutPutTest = 176,
        SounderRelayCircuitDisabled = 181,
        FireRelayDisabled = 182,
        FaultRelayDisabled = 183,
        SounderRelayCircuitEnabled = 184,
        FireRelayEnabled = 185,
        FaultRelayEnabled = 186,
        NetworkZoneInTestMode = 191,
        NetworkZoneInEnabled = 192,
        NetworkZoneInDisabled = 193,
        NetworkZoneInTest = 194,
        NetworkEnableZone = 195,
        NetworkDisableZone = 196,
        NetworkSoundersEnabled = 197,
        NetworkSoundersDisabled = 198,
        NetworkZoneInFault = 199,
        ZoneInFault = 200,
        ID2NetworkDupNode = 203,
        PowerFaultID2Booster = 204,
        AccessLevel1 = 205,
        AccessLevel2 = 206,
        AccessLevel3 = 207,
        AccessLevel4 = 208,
        ControlOutputsEnabled1 = 209,
        ControlOutputsDisabled1 = 210,
        EntireZoneEnable = 228,
        EntireZoneDisable = 229,
        NetworkEntireZoneEnable = 230,
        NetworkEntireZoneDisable = 231,
        LIBCardLoopCPUFault = 257,
        LIBCardLoopCPUPwrRestart = 261,
        LIBCardLoopShortCircuit = 265,
        LIBCardDeviceZeroPresent = 269,
        LIBCardMissing = 273,
        LIBCardLoopEndDriverFault = 277,
        LIBCardLoopSignalDegraded = 281,
        LIBCardROMChkSumErr = 285,
        RS232LinkFault = 288,
        MainsPSUFault = 289,
        PSUChargerFault = 290,
        BatteryLowVoltage = 291,
        BatteryFailure = 292,
        SoftwareFailure = 302,
        SounderCircuit1ShortFault = 306,
        SounderCircuit2ShortFault = 307,
        SounderCircuit1OpenFault = 308,
        SounderCircuit2OpenFault = 309,
        SounderCircuit1RelayFault = 310,
        SounderCircuit2RelayFault = 311,
        EarthFault = 312,
        SounderCircuit3ShortFault = 313,
        SounderCircuit4ShortFault = 314,
        SounderCircuit3OpenFault = 315,
        SounderCircuit4OpenFault = 316,
        SounderCircuit3RelayFault = 317,
        SounderCircuit4RelayFault = 318,
        PanelKeyStuck = 319,
        AuxOutput1Fault = 324,
        AuxOutput2Fault = 325,
        NetworkZoneAssignIncorrect = 347,
        NetworkRefAssingIncorrect = 348,
        ID2NetworkZoneDup = 350,
        ID2NetworkStartUpFaultNetCardMissing = 355,
        ID2NetworkStartUpFaultNoACK = 356,
        ID2NetworkStartUpFaultNoReply = 358,
        ID2NetworkStartUpFaultJOINFail = 360,
        ID2NetworkRunTimeFault = 361,
        ID2ChannelLink1Fault = 362,
        ID2ChannelLink2Fault = 363,
        ID2FlashChecksumErr = 364,
        ID2NetworkOverLoadTimeOut = 365,
        SignalledFaultatPanelInput1 = 395,
        SignalledFaultatPanelInput2 = 396,
        ExternalPSUFault = 332
    }
    public enum enmNotAlarmType
    {
        NOTFire = 0,
        NOTInputActivated1 = 1,
        NOTPreAlarm = 2,
        NOTInputActivated2 = 3,
        NOTIsolate = 4,
        NOTInputActivated3 = 5,
        NOTTestModeFire = 6,
        NOTInputActivated4 = 7,
        NOTFault = 8,
        NOTOutputActivate = 9,
        NOTDeviceTestMode = 10,
        NOTSubAddress1Disable = 11,
        NOTSubAddress2Disable = 12,
        NOTSubAddress3Disable = 13,
        NOTSubAddress4Disable = 14,
        NOTStatusEvent = 15,
    }
    public enum enmNotPRLAlarmType
    {
        NOTFire = 0,
        NOTNonFireAlarm = 1,
        NOTPreAlarm = 2,
        NOTIsolate = 4,
        NOTTestModeFire = 6,
        NOTFault = 8,
        NOTOutputActivate = 9,
        NOTDeviceTestMode = 10,
        NOTDisableZone = 11,
        NOTStatusEvent = 15,
    }
    public enum enmPRLAlarmType
    {
        Fire = 0,
        NonFireAlarm = 1,
        PreAlarm = 2,
        Isolate = 4,
        TestModeFire = 6,
        Fault = 8,
        OutputActivate = 9,
        DeviceTestMode = 10,
        DisableZone = 11,
        StatusEvent = 15,
    }
    public enum EnmDeviceType
    {
        DeviceNotDefined,
        HeatThermal,
        Ionisation,
        Optical,
        Reserved1,
        CallPointManual,
        GeneralControlOutput,
        GeneralMonitoredInput,
        SprinklerSystemMonitor,
        VIEWSensor,
        ConventionalZoneMonitorCDI,
        SounderOutput,
        AUXILIARYModule,
        ConventionalZoneMonitorZMXM512,
        AdvancedMULTISensor,
        Reserved2,
        Reserved3,
        GASSensorInterface,
        LoopBoosterModule,
        SMART3Sensor,
        SMART4Sensor,
        UnmonitoredRelayOutput,
        ViewReferenceSensor,
        Unknown
    }
    public enum EnmMorleyEventNature
    {
        Pre_Alarm_Signal = 4,
        Fire_Alarm_Signal = 5,
        Panel_Reset = 8,
        Evacuation_Alarm = 9,
        Detector_Contaminated = 13,
        No_Reply_From_Detector = 15,
        External_Link_Master_Failed = 18,
        Detector_Data_Corrupted = 19,
        Problem_With_Loop_Wiring = 21,
        Problem_With_Sounder_Circuit = 22,
        Problem_With_PSU = 23,
        Earth_fault = 25,
        Zone_Totally_Disabled = 27,
        No_Reply_From_Slave = 28,
        Bad_Reply_From_Slave = 29,
        Walk_Test = 33,
        Zone_Partially_Disabled = 34,
        Detector_Disabled = 35,
        Relay_Outputs_Disabled = 36,
        Sounder_Outputs_Disabled = 37
    }

    #endregion

    public partial class DraxService : ServiceBase
    {
        #region constants
        // Suffixed with the resolved AmxInstance (AMXTransfer.ReadConfiguredInstanceNumber)
        // so side-by-side service instances don't share a pipe with each other or with
        // the matching Drax360Client instance. Computed, not const, since it depends on
        // config read at runtime — safe to read any time, no startup ordering dependency.
        string kpipenamesend => "DraxTechnologyPipeSend" + AMXTransfer.ReadConfiguredInstanceNumber();
        string kpipenamereturn => "DraxTechnologyPipeReturn" + AMXTransfer.ReadConfiguredInstanceNumber();
        const char kpipedelim = '|';
        // Sentinel sent in place of an empty response. A genuinely empty payload is a
        // zero-length message, which PipeTransmissionMode.Message cannot frame reliably;
        // this token guarantees a real, complete message that the client maps back to "".
        // Must stay byte-for-byte identical to PipeProtocol.EmptyResult on the client.
        const string kpipeemptyresult = "\u0001EMPTY\u0001";
        // How long the service waits on its pipes: for a connected client to
        // send its command, and for the client to answer a forwarded AMX frame.
        const int kpiperequesttimeoutms = 5000;
        const int kpipereplytimeoutms = 5000;

        // Test inputs raised from the client's test box and not yet reset, stored as
        // the off-state event number (on-bit stripped) so "Test Box Reset All" can send
        // a reset for each without the client re-sending them. Static because
        // AMXTransfer news up a DraxService per inbound frame; the set belongs to the
        // service as a whole.
        private static readonly HashSet<int> _testBoxRaised = new HashSet<int>();
        private static readonly object _testBoxLock = new object();

        const string kappname = "DraxTechnology Service";
        const int kfaketimertickseconds = 60;
        const int kfakefireinitialwakeseconds = 0;
        const string klogfilefolder = "System";
        // settings sections
        const string ksettingsetupsection = "SETUP";
        const string ksettingpanelsection = "PANEL";
        const string ksettingmainsection = "MAIN";

        // AMX's own root folder (C:\AMX1), resolved by AmxFolders.Root. Mike's
        // side-by-side instances looked for C:\AMX1\NWM2\Temp\Current.Nwm, never
        // found it, and AMX was never told about the NWM (2026-10-06).
        string amxrootfolder => AmxFolders.Root(configurationbasefolder);

        // Safe as a computed property because configurationbasefolder is set at
        // the top of Run(), before anything reads or writes the file.
        string CURRENTNWMDATAFILE => Path.Combine(amxrootfolder, "Temp", "Current.Nwm");

        private const int NwmMaxNodesKsf = 64;   // Kentec Signifire NWM Maximum nodes in Lite versions
        private const int NwmMaxNodesZx = 255;  // Zetaplex NWM Maximum nodes in Lite versions
        private const int NwmMaxNodesMbs = 1;    // Modbus Slave NWM Maximum nodes in Lite versions
        private const int NwmMaxNodesMbm = 255;  // Modbus NWM Maximum nodes in Lite versions
        private const int NwmMaxNodesMbmv2 = 32;
        private const int NwmMaxNodesAnz = 255;  // AMS-Net NWM Maximum nodes in Lite versions
        private const int NwmMaxNodesCctv = 1;    // CCTV NWM Maximum nodes in Lite versions
        private const int NwmMaxNodesGent = 256;  // Handles domains 0 to 7
        private const int NwmMaxNodesGentPrinter = 256;  // Handles domains 0 to 7
        private const int NwmMaxNodesAdvanced = 599;  // Advanced Electronics NWM Maximum nodes in Lite versions
        private const int NwmMaxNodesAteis = 599;  // Ateis
        private const int NwmMaxNodesGalaxy = 1;
        private const int NwmMaxNodesMenvier = 99;
        private const int NwmMaxNodesMen6000 = 99;
        private const int NwmMaxNodesCooper = 127;
        private const int NwmMaxNodesEuroplex = 128;
        private const int NwmMaxNodesStatic = 128;
        private const int NwmMaxNodesStatic925 = 99;
        private const int NwmMaxNodesNBT = 255;
        private const int NwmMaxNodesPaxton = 1;
        private const int NwmMaxNodesAdventXT = 1;
        private const int NwmMaxNodesQuantec = 1;
        private const int NwmMaxNodesPager = 1;
        private const int NwmMaxNodesEprn = 1;
        private const int NwmMaxNodesAngel = 1;
        private const int NwmMaxNodesSMS = 1;
        private const int NwmMaxNodesEmail = 1;
        private const int NwmMaxNodesGSM = 255;
        private const int NwmMaxNodesDECT = 1;
        private const int NwmMaxNodesZigBee = 1;
        private const int NwmMaxNodesMorley = 99;   // Morley system
        private const int NwmMaxNodesMorleyDXc = 99;   // Morley DXc system
        private const int NwmMaxNodesTCPIP = 255;  // TCPIP
        private const int NwmMaxNodesEIP = 255;  // TCPIP V2
        private const int NwmMaxNodesRSM = 255;
        private const int NwmMaxNodesHaesHS = 64;
        private const int NwmMaxNodesNotifier = 127;
        private const int NwmMaxNodesPlan = 1;    // Plan access Network Manager
        private const int NwmMaxNodesProtec = 63;
        private const int NwmMaxNodesRHT = 1;
        private const int NwmMaxNodesKidde = 99;
        private const int NwmMaxNodesADT = 99;
        private const int NwmMaxNodesCTec = 99;
        private const int NwmMaxNodesActionair = 32;
        private const int NwmMaxNodesPearl = 99;
        private const int NwmMaxNodesZiton = 99;
        private const int NwmMaxNodesEsser = 99;
        private const int NwmMaxNodesAteisVelox = 99;
        private const int NwmMaxNodesEDA = 99;
        private const int NwmMaxNodesTAK = 99;
        private const int NwmMaxNodesELO = 99;
        private const int NwmMaxNodesMAX = 99;
        private const int NwmMaxNodesSYNCCTV = 1;
        private const int NwmMaxNodesInspire = 127;

        // static readonly (not const) so the AmxLite==1 lite-mode branch in
        // GetNwmMaxNodes isn't compile-time-folded to dead code (CS0162) while
        // the lite path remains a TODO. Value is still 0 = full AMX1.
        private static readonly int AmxLite = 0; // 0=full AMX1, else value = Lite version  TODO

        // RSM Constants Start
        const int krsmport = 1471;

        protected SerialPort serialport { get; set; }

        #endregion

        #region private variables

        // RSM Start
        private TcpListener rsmtcpListener;
        private CancellationTokenSource rsmcancellationTokenSource;
        private bool rsmisListening = false;
        // RSM End


        // TCP shadow fields (_port, _address, _tcpClient, _connected, _stream,
        // _writer, _heartbeatTimer) were leftover from before the connection
        // was extracted into AMXTransfer; all dead, deleted 2026-05-23.
        // AMXTransfer.Instance now owns the connection lifecycle.
        private NamedPipeServerStream pipeserversend = null;

        private string panel = "";
        private string configurationbasefolder = "";

        // Copy-on-write: every mutation replaces the list wholesale instead
        // of editing it in place. The list is iterated lock-free from the
        // fake-mode timers, the AMX receive thread, MQTT callbacks, the pipe
        // server and WMI device-change callbacks — a SERVICERESTART clearing
        // it mid-iteration threw "collection was modified" (silently eating
        // control commands, and fatal from a timer callback). Readers always
        // enumerate a stable snapshot; only assign, never Add/Clear in place.
        private volatile List<AbstractPanel> abstractpanels = new List<AbstractPanel>();

        private List<System.Threading.Timer> faketimers = new List<System.Threading.Timer>();

        private int indent = 0;
        private string[] args = null;
        private int fakemode = 0;
        private Mutex filelockmutex = new Mutex();

        public bool DebugLog { get; set; }

        #endregion

        #region private methods
        private string friendlytimestamp()
        {
            if (indent > 0) return "";

            var ukTimeZone = TimeZoneInfo.FindSystemTimeZoneById("GMT Standard Time");
            var ukTime = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, ukTimeZone);

            string ret = ukTime.ToString("dd-MM-yyyy HH:mm:ss.fff", CultureInfo.InvariantCulture);

            return ret + " ";
        }

        private void ln(string message, EventLogEntryType eventtype = EventLogEntryType.Information)
        {
            Console.WriteLine(DateTime.Now + ": " + "".PadLeft(indent, '\t') + message);
            Console.ResetColor();
            log(message);
            //EventLog.WriteEntry(message, EventLogEntryType.Information);
        }

        private void kvp(string key, object value)
        {
            Console.ForegroundColor = ConsoleColor.DarkYellow;
            Console.Write("".PadLeft(indent, '\t') + key.Trim());

            Console.ResetColor();
            Console.WriteLine(" = " + value);

            Console.ResetColor();
            log(key + " = " + value);
        }

        private void dumpavailableserialports()
        {
            string[] ports = SerialPort.GetPortNames();
            if (ports.Length == 0)
            {
                warning("No Available Serial Ports");
                return;
            }
            title("Available Serial Ports");
            indent++;
            foreach (string port in ports)
            {
                ln(port);
            }
            indent--;
        }

        private void log(string message, EventLogEntryType eventtype = EventLogEntryType.Information)
        {
            if (this.DebugLog != true) return;
            filelockmutex.WaitOne();
            try
            {
                // Logs go to AMX's own System folder (C:\AMX1\System), beside
                // AMX's logs, not the instance's NWM{n}\System — James, Kentec
                // visit 2026-10-09. Single legacy installs resolve to the same
                // place because amxrootfolder is then the base folder itself.
                string logdir = Path.Combine(amxrootfolder, klogfilefolder);
                if (!Directory.Exists(logdir))
                    Directory.CreateDirectory(logdir);
                // Cache the log-name stem: getpanel() constructs a complete
                // panel driver (ini checks, directory create) per call, and
                // this ran on every log line while holding the log mutex.
                // The panel type is fixed for the life of the process.
                if (_logFileNameCache == null)
                    _logFileNameCache = getpanel().GetFileName;
                string workinglogfile = Path.Combine(logdir, DateTime.Now.ToString("yyyy-MM-dd-") + _logFileNameCache + ".log");
                // Open each day's file with the version, so a single log says
                // which build wrote it without going back to the startup day's
                // (Mike, 2026-12-14).
                if (!File.Exists(workinglogfile))
                    File.AppendAllText(workinglogfile, friendlytimestamp() + " Version = " + ServiceVersion() + "\r\n");
                File.AppendAllText(workinglogfile, friendlytimestamp() + " " + message + "\r\n");
            }
            catch (Exception ex)
            {
                EventLogger.WriteToEventLog("Log write failed: " + ex.Message, EventLogEntryType.Warning);
            }
            finally
            {
                filelockmutex.ReleaseMutex();
            }
        }

        private string _logFileNameCache;

        private static string _serviceVersion;

        private static string ServiceVersion()
        {
            if (_serviceVersion == null)
            {
                try
                {
                    _serviceVersion = Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyFileVersionAttribute>()?.Version ?? "unknown";
                }
                catch
                {
                    _serviceVersion = "unknown";
                }
            }
            return _serviceVersion;
        }

        private void pad()
        {
            Console.WriteLine(DateTime.Now + ": ");
        }
        private void title(string msg)
        {
            Console.ForegroundColor = ConsoleColor.Cyan;
            ln(msg);
        }

        private void warning(string warningmessage)
        {
            Console.ForegroundColor = ConsoleColor.Magenta;
            ln("Warning " + warningmessage, EventLogEntryType.FailureAudit);
        }

        private void init_service()
        {
            // SERVICERESTART re-enters this method while the previous panel
            // is still holding its SerialPort. Clearing the collection drops
            // our reference but leaves the port owned by the GC-pending panel,
            // so the fresh StartUp() below can't reopen the COM port and the
            // writer queue gets stuck on "Port not open, command queued for
            // later" (AbstractPanel.serialsend). Shutdown explicitly here —
            // mirrors the OnStop path further down.
            foreach (AbstractPanel ap in abstractpanels)
            {
                try { ap.OutsideEvents -= Sp_Fire; } catch { }
                try { ap.Shutdown(); } catch { }
            }
            abstractpanels = new List<AbstractPanel>();

            // Same story for the fake-mode timers: Clear() drops the refs
            // but the underlying threading.Timer keeps firing. Dispose first.
            foreach (System.Threading.Timer t in faketimers)
            {
                try { t.Dispose(); } catch { }
            }
            faketimers.Clear();

            // Make this instance reachable from AMXTransfer's MTX: handler.
            OnManualControlFile = this.DispatchAmxFile;
            OnAmxPipeCommand = this.DispatchAmxPipeCommand;
            OnMqttCommand = this.DispatchMqttCommand;

            // used to just load our settings from the ini file
            AbstractPanel apbase = getpanel();

            // Panels that are a single connection, not the per-COM-port loop below.
            switch (panel)
            {
                case "EMAIL":
                    StartSinglePanel(panel);
                    StartDeviceWatcher();
                    return;

                case "RSM":
                    StartSinglePanel(panel);

                    try
                    {
                        // SERVICERESTART re-enters here with the previous listener
                        // still bound to the port — a fresh TcpListener.Start()
                        // then throws address-in-use and the catch below tears down
                        // the NEW (dead) listener, leaving no RSM transport at all
                        // until a full service restart. Stop the old one first;
                        // its accept loop exits on the cancelled token.
                        rsmStopListener();

                        rsmtcpListener = new TcpListener(IPAddress.Any, krsmport);
                        rsmtcpListener.Start();

                        rsmcancellationTokenSource = new CancellationTokenSource();
                        rsmisListening = true;


                        Task.Run(() => rsmListenForConnections(rsmcancellationTokenSource.Token));
                    }
                    catch (Exception)
                    {
                        //MessageBox.Show($"Error starting listener: {ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        rsmStopListener();
                    }

                    StartDeviceWatcher();
                    return;

                // Galaxy Dimension over its Ethernet module - IP-only (Mike,
                // 2026-08-17).
                case "GALAXY":
                    StartSinglePanel(panel);
                    return;

                // Autoflame Mk8 DTI boiler controller, polled over Modbus. One
                // driver per [ConnectionN] in AflMan.ini (several DTIs on
                // their own IPs, like Taktis), else the single DTI in [SetUp]
                // over TCP or RTU. The driver runs its own poll loop and its
                // own fake-mode script, so no fake timer here.
                case "AUTOFLAME":
                    List<AutoflameConnectionSettings> dtis = ReadAutoflameConnections(apbase);
                    if (dtis.Count > 0)
                        StartAutoflameConnections(dtis);
                    else
                        StartSinglePanel(panel);
                    return;

                case "TAKTIS":
                    // Multi-IP build: one PanelTaktis per [ConnectionN] entry in
                    // Takman.ini, mixed standalone/network (James's requirement),
                    // capped by the licence's maximum-IP-addresses key. A site
                    // with no [ConnectionN] sections falls through to the legacy
                    // single-connection path below, unchanged.
                    List<TaktisConnectionSettings> conns = ReadTaktisConnections(apbase);
                    if (conns.Count > 0)
                    {
                        StartTaktisConnections(conns);
                        return;
                    }
                    break;
            }

            string ext = apbase.Extension.ToUpper();
            for (int i = 1; i < 7; i++)
            {
                string panel = ksettingpanelsection + i;

                // now work out the settings for this panel                               
                int port = 0;


                if (ext == "MORLEY" || (ext == "MAX" && i == 1))
                {
                    port = apbase.GetSetting<int>("SETUP", "CommPort");
                }
                else
                {
                    port = apbase.GetSetting<int>(panel, "CommPort");
                }

                if (port <= 0) continue;

                string identifier = "COM" + port;
                AbstractPanel ap = getpanel(identifier);

                ap.StartUp(fakemode);
                ap.OutsideEvents += Sp_Fire;

                // we are in fake mode
                if (this.fakemode > 0)
                {
                    ln("Opened Fake " + identifier + " Mode " + fakemode);

                    faketimers.Add(new System.Threading.Timer(fake_timer, identifier, kfakefireinitialwakeseconds * 1000, kfaketimertickseconds * 1000));
                }
                else
                { }

                abstractpanels = new List<AbstractPanel>(abstractpanels) { ap };
                break;
            }


            // If any old transfer files were found, put them in the transfer queue

            var mytMaxNWMBuffers = 64;
            var tempPath = Path.Combine(configurationbasefolder, "Temp");
            // Fresh install: Temp doesn't exist yet and GetFiles would throw,
            // aborting init_service before any panel started.
            Directory.CreateDirectory(tempPath);
            // Chronological order, oldest first. Name ordering is wrong twice
            // over: lexicographically "1000" sorts before "998", so replay ran
            // out of order and the excess-trim below deleted the NEWEST events
            // instead of the oldest; and the file-number counter wraps at
            // kmaxfilenumber, so even numeric ordering misorders across a wrap.
            // Write time is the same wrap-safe key determinelastfilenumber uses.
            var files = new DirectoryInfo(tempPath).GetFiles("*." + ext)
                                 .OrderBy(fi => fi.LastWriteTime)
                                 .Select(fi => fi.Name)
                                 .ToList();

            // Pathological-backlog guard. Files are normally deleted on AMX's
            // MAK ack (AMXTransfer.cs); a folder this full means the ack-delete
            // path was broken (e.g. the historical Substring(9) bug) or AMX has
            // been offline long enough that nothing here represents real recent
            // activity. Replaying it would flood AMX with stale events — purge
            // instead and log a warning. Threshold = 2x the per-pass buffer
            // size; legitimate crash-recovery scenarios stay well below this.
            const int kBacklogSanityLimit = 128;
            if (files.Count > kBacklogSanityLimit)
            {
                ln($"WARNING: {files.Count} .GEN files in {tempPath} exceeds " +
                   $"sanity limit ({kBacklogSanityLimit}). Skipping replay and " +
                   "purging — the ack-delete path was likely broken when these " +
                   "were written. Check AMX connectivity if this recurs.");
                foreach (var f in files)
                {
                    try { File.Delete(Path.Combine(tempPath, f)); }
                    catch (Exception ex) { Debug.WriteLine($"Could not delete '{f}': {ex.Message}"); }
                }
                files.Clear();
            }

            if (files.Count > 0)
            {
                int x;
                if (files.Count < (mytMaxNWMBuffers - 4))
                {
                    // Transfer all files
                    x = 1;
                }
                else
                {
                    // Transfer just the last mytMaxNWMBuffers - 4
                    x = files.Count - mytMaxNWMBuffers + 4;
                }

                if (x > 1)
                {
                    // Erase excess transfer files
                    for (int n = 1; n <= x - 1; n++)
                    {
                        var filePath = Path.Combine(tempPath, files[n - 1]);
                        try
                        {
                            if (File.Exists(filePath))
                                File.Delete(filePath);
                        }
                        catch (Exception ex)
                        {
                            // Log or handle as needed
                            Debug.WriteLine($"Could not delete file '{filePath}': {ex.Message}");
                        }
                    }
                }
                for (int n = x; n <= files.Count; n++)
                {
                    // Enqueue only. The file's lifetime belongs to the MAK-ack
                    // delete path (ScheduleDelete on MAK, orphan re-send if AMX
                    // never acks) — deleting here raced the sender thread and
                    // could remove the file before AMX had read it.
                    AMXTransfer.Instance.SendMessage("NTX:" + Path.Combine(tempPath, files[n - 1]));
                }
            }
            PassNWMDataToAMX1();
            StartDeviceWatcher();
        }

        // Maps NWM channel numbers in Current.Nwm to panel names.
        // Add entries here when new channel→panel relationships are identified.
        // Channels per App.config.txt: AUTESPA = 1070, Inspire = 1080.
        private static readonly Dictionary<string, string> NwmHandlePanelMap = new()
        {
            { "1070=", "AUTESPA" },
            { "1080=", "INSPIRE" },
            { "200=", "GENT" },
        };

        private string DetectPanelFromCurrentNwm()
        {
            if (!File.Exists(CURRENTNWMDATAFILE)) return null;
            try
            {
                // The [DDEChannel]/[TCPChannel] sections list EVERY licensed
                // channel with a per-instance enabled flag — Mike's real AMX2
                // file (2026-08-11, Drax Demo v3.0.0.Beta18) carries "1070=0"
                // above "1080=1": Autronica licensed on the machine but not
                // this instance, Inspire live here. Match on the flag, not
                // mere presence — a presence match returned the first channel
                // in file order and mis-detected AUTESPA for an Inspire
                // instance. Line must START with the channel key so "1=1"
                // and the numbered A/B info rows can't collide.
                foreach (var rawline in File.ReadAllLines(CURRENTNWMDATAFILE))
                {
                    string line = rawline.Trim();
                    foreach (var kv in NwmHandlePanelMap)
                    {
                        if (!line.StartsWith(kv.Key)) continue;
                        string flag = line.Substring(kv.Key.Length).Trim();
                        if (int.TryParse(flag, out int enabled) && enabled != 0)
                            return kv.Value;
                    }
                }
            }
            catch { }
            return null;
        }

        private void PersistPanelToConfig(string panelName)
        {
            string configPath = Path.Combine(configurationbasefolder, "DraxTechnology.dll.config");
            if (!File.Exists(configPath)) return;
            try
            {
                string encrypted = AesDecryptor.EncryptOpenSSLCtr(panelName, "");
                string[] cfgLines = File.ReadAllLines(configPath);
                for (int i = 0; i < cfgLines.Length; i++)
                {
                    if (cfgLines[i].Contains("<add key=\"Panels\""))
                    {
                        string ind = cfgLines[i].Substring(0, cfgLines[i].Length - cfgLines[i].TrimStart().Length);
                        cfgLines[i] = $"{ind}<add key=\"Panels\" value=\"{encrypted}\" />";
                    }
                }
                File.WriteAllLines(configPath, cfgLines);
            }
            catch (Exception ex)
            {
                EventLogger.WriteToEventLog("Panel config persist failed: " + ex.Message, EventLogEntryType.Warning);
            }
        }

        private void PassNWMDataToAMX1()
        {
            if (!File.Exists(CURRENTNWMDATAFILE))
            {
                EventLogger.WriteToEventLog(CURRENTNWMDATAFILE + " NOT found — AMX may not be running yet", EventLogEntryType.Warning);
                return;
            }

            // Cross-process gate: all the service instances read-modify-write
            // the one shared Current.Nwm, and AMX starts them together — two
            // first-time registrations racing can otherwise count the same
            // total and claim the same index.
            using var nwmGate = new System.Threading.Mutex(false, @"Global\DraxTechnologyCurrentNwm");
            bool gateHeld = false;
            try { gateHeld = nwmGate.WaitOne(TimeSpan.FromSeconds(10)); }
            catch (System.Threading.AbandonedMutexException) { gateHeld = true; }

            try
            {
                // Re-registration REPLACES our own block, reusing its index, so
                // Startup= and version stay current and a restart can't append
                // a duplicate section (the file grew a block per service start
                // and the indexes drifted — caught 2026-08-12). Only a
                // first-ever registration appends, indexed by the count of
                // ProgName= blocks so the numbering stays contiguous (Mike's
                // model). The sweep removes EVERY block carrying our ProgName,
                // which also cleans duplicates accumulated by earlier builds.
                var nwmLines = new List<string>(File.ReadAllLines(CURRENTNWMDATAFILE));
                string marker = "ProgName=" + panel + " Network Manager";
                int ownIndex = -1;
                while (true)
                {
                    int hit = nwmLines.FindIndex(l => l.Contains(marker));
                    if (hit < 0) break;
                    int blockStart = hit, blockEnd = nwmLines.Count;
                    for (int j = hit - 1; j >= 0; j--)
                    {
                        string t = nwmLines[j].TrimStart();
                        if (t.StartsWith("["))
                        {
                            blockStart = j;
                            if (ownIndex < 0)
                                int.TryParse(t.Trim().Trim('[', ']'), out ownIndex);
                            break;
                        }
                    }
                    for (int j = hit + 1; j < nwmLines.Count; j++)
                    {
                        if (nwmLines[j].TrimStart().StartsWith("[")) { blockEnd = j; break; }
                    }
                    nwmLines.RemoveRange(blockStart, blockEnd - blockStart);
                }

                int allProgNameCount = ownIndex >= 0
                    ? ownIndex
                    : nwmLines.Count(l => l.Contains("ProgName="));

                File.WriteAllLines(CURRENTNWMDATAFILE, nwmLines);

                using (StreamWriter w = File.AppendText(CURRENTNWMDATAFILE))
                {
                    AbstractPanel apbase = getpanel();
                    string ext = apbase.Extension.ToUpper();
                    int port = (ext == "MORLEY" || ext == "MAX")
                        ? apbase.GetSetting<int>("SETUP", "CommPort")
                        : apbase.GetSetting<int>("PANEL1", "CommPort");
                    int baud = apbase.GetSetting<int>("SETUP", "BAUDRATE");
                    string parity = apbase.GetSetting<string>("SETUP", "PARITY") ?? " ";
                    if (parity.Length == 0) parity = " ";
                    int databits = apbase.GetSetting<int>("SETUP", "DATABITS");
                    int stopbits = apbase.GetSetting<int>("SETUP", "STOPBITS");
                    // AssemblyFileVersion (1.0.0.N) - the release number. GetName().Version
                    // is the pinned AssemblyVersion and wrote 1.0.0.0 into Current.Nwm,
                    // which is the version AMX displays for the NWM (Mike, 2026-07-23).
                    string versionString = System.Reflection.Assembly.GetExecutingAssembly()
                        .GetCustomAttribute<System.Reflection.AssemblyFileVersionAttribute>().Version;
                    string result = System.Globalization.CultureInfo.CurrentCulture.TextInfo.ToTitleCase(panel.ToLower());
                    string exePath = Environment.ProcessPath!;
                    string exeDateTime = File.GetLastWriteTime(exePath).ToString("dd/MM/yyyy HH:mm:ss");

                    w.WriteLine("[" + allProgNameCount + "]\r\nProgName=" + panel + " Network Manager");

                    w.WriteLine("Name=" + panel + "\r\nVersion=" + versionString + "\r\nNodeName=" + panel + " Fire Panel");
                    int giamx1offset = apbase.GetSetting<int>("SETUP", "GIAMX1OFFSET");
                    w.WriteLine("Offset="+ giamx1offset+"\r\nFirstNode=1\r\nLastNode=" + GetNwmMaxNodes(0, "NwmHandle" + result));
                    w.WriteLine("Startup=" + DateTime.Now);
                    w.WriteLine("1A=NWM DLL File Date\r\n1B=" + exeDateTime);
                    w.WriteLine("2A=" + panel + " Panel Timeout\r\n2B=None");
                    w.WriteLine("3A=Communications Port 1\r\n3B=COM" + port);
                    w.WriteLine("4A=Communications Port 2\r\n4B=COM1");
                    w.WriteLine("5A=Communications Port 3\r\n5B=COM1");
                    w.WriteLine("6A=Communications Port 4\r\n6B=COM1");
                    w.WriteLine("7A=Communications Port 5\r\n7B=COM1");
                    w.WriteLine("8A=Communications Port 6\r\n8B=COM1");
                    w.WriteLine("9A=Comms Port 1 Settings\r\n9B=" + baud + "," + parity.ToLower().Substring(0, 1) + "," + databits + "," + stopbits);
                    w.WriteLine("10A=Comms Port 2 Settings\r\n10B=9600,e,8,1");
                    w.WriteLine("11A=Comms Port 3 Settings\r\n11B=9600,e,8,1");
                    w.WriteLine("12A=Comms Port 4 Settings\r\n12B=9600,e,8,1");
                    w.WriteLine("13A=Comms Port 5 Settings\r\n13B=9600,e,8,1");
                    w.WriteLine("14A=Comms Port 6 Settings\r\n14B=9600,e,8,1");
                    w.WriteLine("15A=\r\n15B=\r\n16A=\r\n16B=\r\n17A=\r\n17B=\r\n18A=\r\n18B=\r\n19A=\r\n19B=\r\n20A=\r\n20B=\r\n21A=\r\n21B=\r\n22A=\r\n22B=\r\n23A=\r\n23B=\r\n24A=\r\n24B=\r\n25A=\r\n25B=");
                    w.Flush();
                }
            }
            catch (Exception ex)
            {
                EventLogger.WriteToEventLog("Current.Nwm update failed: " + ex.Message, EventLogEntryType.Warning);
            }
            finally
            {
                if (gateHeld) nwmGate.ReleaseMutex();
            }
        }
        public int GetNwmMaxNodes(int nwmHandle, string type)
        {
            switch (type)
            {
                case "NwmHandleAdvanced":
                    if (AmxLite == 1)
                        return 1;
                    else
                        return NwmMaxNodesAdvanced;

                case "NwmHandleGalaxy": return NwmMaxNodesGalaxy;
                case "NwmHandleMenvier": return NwmMaxNodesMenvier;
                case "NwmHandleMen6000": return NwmMaxNodesMen6000;
                case "NwmHandleCooper": return NwmMaxNodesCooper;
                case "NwmHandleStatic": return NwmMaxNodesStatic;
                case "NwmHandleStatic925": return NwmMaxNodesStatic925;
                case "NwmHandleNBT": return NwmMaxNodesNBT;
                case "NwmHandlePaxton": return NwmMaxNodesPaxton;
                case "NwmHandleAdventXT": return NwmMaxNodesAdventXT;
                case "NwmHandleQuantec": return NwmMaxNodesQuantec;
                case "NwmHandleEuroplex": return NwmMaxNodesEuroplex;
                case "NwmHandleCctv": return NwmMaxNodesCctv;
                case "NwmHandleKsf": return NwmMaxNodesKsf;
                case "NwmHandleZx": return NwmMaxNodesZx;
                case "NwmHandleMbs": return NwmMaxNodesMbs;
                case "NwmHandleMbm": return NwmMaxNodesMbm;
                case "NwmHandleMbmv2": return NwmMaxNodesMbmv2;
                case "NwmHandleAnz": return NwmMaxNodesAnz;
                case "NwmHandlePager": return NwmMaxNodesPager;
                case "NwmHandleEprn": return NwmMaxNodesEprn;
                case "NwmHandleAngel": return NwmMaxNodesAngel;
                case "NwmHandleSMS": return NwmMaxNodesSMS;
                case "NwmHandleEmail": return NwmMaxNodesEmail;
                case "NwmHandleGSM": return NwmMaxNodesGSM;
                case "NwmHandleDECT": return NwmMaxNodesDECT;
                case "NwmHandleZigBee": return NwmMaxNodesZigBee;
                case "NwmHandleMorley": return NwmMaxNodesMorley;
                case "NwmHandleMorleyDXc": return NwmMaxNodesMorleyDXc;
                case "NwmHandleTCPIP": return NwmMaxNodesTCPIP;
                case "NwmHandleEIP": return NwmMaxNodesEIP;
                case "NwmHandleRSM": return NwmMaxNodesRSM;
                case "NwmHandleHaesHS": return NwmMaxNodesHaesHS;
                case "NwmHandleNotifier": return NwmMaxNodesNotifier;
                case "NwmHandlePlan": return NwmMaxNodesPlan;
                case "NwmHandleGent": return NwmMaxNodesGent;
                case "NwmHandleGentPrinter": return NwmMaxNodesGentPrinter;
                case "NwmHandleProtec": return NwmMaxNodesProtec;
                case "NwmHandleRHT": return NwmMaxNodesRHT;
                case "NwmHandleAteis": return NwmMaxNodesAteis;
                case "NwmHandleKidde": return NwmMaxNodesKidde;
                case "NwmHandleADT": return NwmMaxNodesADT;
                case "NwmHandleCTec": return NwmMaxNodesCTec;
                case "NwmHandleActionair": return NwmMaxNodesActionair;
                case "NwmHandlePearl": return NwmMaxNodesPearl;
                case "NwmHandleZiton": return NwmMaxNodesZiton;
                case "NwmHandleEsser": return NwmMaxNodesEsser;
                case "NwmHandleEDA": return NwmMaxNodesEDA;
                case "NwmHandleELO": return NwmMaxNodesELO;
                case "NwmHandleTAK": return NwmMaxNodesTAK;
                case "NwmHandleMAX": return NwmMaxNodesMAX;
                case "NwmHandleSYNCCTV": return NwmMaxNodesSYNCCTV;
                case "NwmHandleInspire": return NwmMaxNodesInspire;

                default:
                    return 0;
            }
        }

        private void Sp_Fire(object sender, EventArgs e)
        {
            CustomEventArgs ex = e as CustomEventArgs;
            string msg = ex.Message.ToString();
            bool notifyui = ex.NotifyUI;
            ln(msg);
            if (notifyui)
            {
                sendreturncmd(msg);
                // Supplementary human-readable mirror for the open head-end; the
                // structured event stream is published separately from CSAMX.
                MqttTransfer.Instance.PublishLog(msg);
            }
        }

        private void Sp_Log(object sender, EventArgs e)
        {
            CustomEventArgs ex = e as CustomEventArgs;
            string msg = ex.Message.ToString();
            ln(msg);
        }

        private void fake_timer(object sender)
        {
            // Guarded end to end: this is a Threading.Timer callback, so any
            // escape (a Parse throw on a bad FakeString, a panel torn down by
            // SERVICERESTART mid-tick) is an unhandled background-thread
            // exception and kills the whole process. SerialPort_Datareceived
            // guards its Parse; this is the only other Parse entry point.
            try
            {
                string identifier = sender.ToString();
                ln("Fake Timer Tick " + identifier);

                AbstractPanel ourabstractpanel = null;
                foreach (AbstractPanel ap in abstractpanels)
                {
                    if (ap.Identifier == identifier)
                    {
                        ourabstractpanel = ap;
                        break;
                    }
                }
                if (ourabstractpanel == null) return;

                string read = ourabstractpanel.FakeString;

                byte[] bytes = Encoding.ASCII.GetBytes(read);

                // fake_timer feeds the panel directly and never goes through
                // SerialPort_Datareceived, so stamp lastDataReceived here — this is
                // the only "message received" signal GETCOMMPORTSTATUS has in fake mode.
                ourabstractpanel.lastDataReceived = DateTime.Now;

                ourabstractpanel.Parse(bytes);
            }
            catch (Exception ex)
            {
                ln("fake_timer error: " + ex.Message, EventLogEntryType.Warning);
            }
        }
        // Upper bound on [ConnectionN] sections probed in Takman.ini — 255
        // per Chris (2026-08-18, the sales-side maximum for Taktis/Galaxy
        // estates; a site can mix standalone and networked connections, e.g.
        // ten standalone plus one networked). Probing is a dictionary lookup
        // per section, so the wide bound costs nothing. Gaps are tolerated.
        private const int kMaxTaktisConnectionSections = 255;

        private static List<TaktisConnectionSettings> ReadTaktisConnections(AbstractPanel settings)
        {
            // Resolve every connection's EFFECTIVE offset here (entry Offset,
            // else the shared [SetUp] giAmx1Offset) so that the uniqueness
            // check, the sibling exclusion set and the claim matching all
            // work on real AMX identities. Leaving the -1 sentinel unresolved
            // was the root of the mixed-offset misrouting: two connections
            // could share an AMX identity unnoticed, or a control could be
            // claimed by the wrong connection's fallback arithmetic.
            int setupOffset = settings.GetSetting<int>(ksettingsetupsection, "giAmx1Offset");
            var ret = new List<TaktisConnectionSettings>();
            for (int i = 1; i <= kMaxTaktisConnectionSections; i++)
            {
                string section = "CONNECTION" + i;
                string ip = settings.GetSetting<string>(section, "IPAddress");
                if (string.IsNullOrWhiteSpace(ip)) continue;
                string mode = settings.GetSetting<string>(section, "Mode") ?? "";
                // Offset needs the absent-vs-zero distinction (0 is a valid
                // explicit offset), so read it as a string first.
                string offsetRaw = settings.GetSetting<string>(section, "Offset");
                int offset = -1;
                if (!string.IsNullOrWhiteSpace(offsetRaw)) int.TryParse(offsetRaw.Trim(), out offset);
                ret.Add(new TaktisConnectionSettings
                {
                    Index = i,
                    IPAddress = ip.Trim(),
                    Port = settings.GetSetting<int>(section, "IPPort"),
                    Standalone = mode.Trim().Equals("Standalone", StringComparison.OrdinalIgnoreCase),
                    PanelNumber = settings.GetSetting<int>(section, "PanelNumber"),
                    ClientID = settings.GetSetting<int>(section, "ClientID"),
                    Offset = offset >= 0 ? offset : setupOffset,
                    MaxPanels = settings.GetSetting<int>(section, "MaxPanels"),
                });
            }
            return ret;
        }

        // The licence's maximum-allowed-IP-addresses value (James, 2026-08-17:
        // "another key in the licence file to store the maximum allowed IP
        // addresses"). The licence reaches the service as Current.Nwm, which
        // AMX writes — the key NAME below is provisional until James confirms
        // it; the parse is deliberately section-agnostic and accepts the
        // likely spellings so his side can land without another service build.
        // Returns -1 when the key is absent or the file is unreadable;
        // EffectiveMaxIpConnections decides what that means.
        private int ReadLicensedMaxIpConnections()
        {
            if (!File.Exists(CURRENTNWMDATAFILE)) return -1;
            // Same cross-process gate the registration writer holds — an
            // unguarded read racing AMX's bulk service start can hit a
            // sharing violation mid rewrite.
            using var nwmGate = new System.Threading.Mutex(false, @"Global\DraxTechnologyCurrentNwm");
            bool gateHeld = false;
            try { gateHeld = nwmGate.WaitOne(TimeSpan.FromSeconds(10)); }
            catch (System.Threading.AbandonedMutexException) { gateHeld = true; }
            if (!gateHeld)
            {
                // Never read the file the writer is mid-rewrite on — the
                // guard existed for exactly that. Fail closed: treat the key
                // as absent (restrictive cap) rather than risk a torn read.
                ln("Taktis licence: Current.Nwm gate not acquired within 10s — treating the maximum-IP key as absent", EventLogEntryType.Warning);
                return -1;
            }
            try
            {
                string[] keyNames = { "MAXIMUMIPADDRESSES", "MAXIPADDRESSES", "MAXIPS" };
                foreach (string rawline in File.ReadAllLines(CURRENTNWMDATAFILE))
                {
                    string line = rawline.Trim();
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim().ToUpperInvariant();
                    if (!keyNames.Contains(key)) continue;
                    if (int.TryParse(line.Substring(eq + 1).Trim(), out int max) && max >= 0)
                        return max;
                }
            }
            catch (Exception ex)
            {
                ln("Taktis licence: Current.Nwm read failed (" + ex.Message + ") — treating the maximum-IP key as absent", EventLogEntryType.Warning);
            }
            finally
            {
                if (gateHeld) { try { nwmGate.ReleaseMutex(); } catch { } }
            }
            return -1;
        }

        // The licence key in Current.Nwm wins. Without one, a site defaults to
        // a single connection, unless this machine's own config carries
        // TaktisMaxIpConnections: an interim, per-machine setting for test
        // sites (Kentec) while James's licence line is a while off (Mike,
        // 2026-10-27). AMX rebuilds Current.Nwm at every start, so a hand-added
        // key there can't hold; DraxTechnology.dll.config is never touched by
        // AMX and no MSI ships the setting, so the default stays at 1.
        // configKey names the per-machine fallback for each panel type
        // (TaktisMaxIpConnections, AutoflameMaxIpConnections).
        private int EffectiveMaxIpConnections(string configKey, out string source)
        {
            int licensed = ReadLicensedMaxIpConnections();
            if (licensed >= 0)
            {
                source = "licence key in Current.Nwm";
                return licensed;
            }
            string local = ConfigurationManager.AppSettings[configKey]?.Trim();
            if (int.TryParse(local, out int configured) && configured >= 1)
            {
                source = "no licence key; " + configKey + " in this machine's config";
                return configured;
            }
            source = "no licence key in Current.Nwm";
            return 1;
        }

        // [ConnectionN] sections of AflMan.ini, one per DTI. PanelNumber
        // defaults to N, so Connection1..3 land on AMX nodes 1..3 (+ offset).
        private static List<AutoflameConnectionSettings> ReadAutoflameConnections(AbstractPanel settings)
        {
            int setupOffset = settings.GetSetting<int>(ksettingsetupsection, "giAmx1Offset");
            var ret = new List<AutoflameConnectionSettings>();
            for (int i = 1; i <= kMaxTaktisConnectionSections; i++)
            {
                string section = "CONNECTION" + i;
                string ip = settings.GetSetting<string>(section, "IPAddress");
                if (string.IsNullOrWhiteSpace(ip)) continue;
                // Offset and PanelNumber need absent-vs-zero (0 is a valid offset).
                string offsetRaw = settings.GetSetting<string>(section, "Offset");
                int offset = int.TryParse(offsetRaw?.Trim(), out int o) && o >= 0 ? o : setupOffset;
                int panelNumber = settings.GetSetting<int>(section, "PanelNumber");
                ret.Add(new AutoflameConnectionSettings
                {
                    Index = i,
                    IPAddress = ip.Trim(),
                    Port = settings.GetSetting<int>(section, "IPPort"),
                    ModbusID = settings.GetSetting<int>(section, "ModbusID"),
                    PanelNumber = panelNumber > 0 ? panelNumber : i,
                    Offset = offset,
                    Burners = settings.GetSetting<string>(section, "Burners"),
                });
            }
            return ret;
        }

        // Same licence rule as Taktis: the maximum-IP key caps how many DTIs
        // run (1 when absent), and two DTIs may not share an AMX node.
        private void StartAutoflameConnections(List<AutoflameConnectionSettings> dtis)
        {
            int cap = EffectiveMaxIpConnections("AutoflameMaxIpConnections", out string capSource);
            ln("Autoflame licence: " + cap + " connection(s) allowed (" + capSource + ")");

            var nodes = new HashSet<int>();
            var valid = new List<AutoflameConnectionSettings>();
            foreach (var c in dtis)
            {
                int amxNode = c.PanelNumber + c.Offset;
                if (!nodes.Add(amxNode))
                {
                    ln("Autoflame Connection" + c.Index + " (" + c.IPAddress + ") lands on AMX node " + amxNode
                        + " which another connection already owns — connection not started", EventLogEntryType.Error);
                    continue;
                }
                valid.Add(c);
            }

            if (valid.Count > cap)
            {
                ln("Autoflame licence: " + valid.Count + " valid IP connection(s) configured but the licence allows " + cap
                    + " — refused: " + string.Join(", ", valid.Skip(cap).Select(c => "Connection" + c.Index + " (" + c.IPAddress + ")")),
                    EventLogEntryType.Error);
                valid = valid.Take(cap).ToList();
            }

            foreach (var c in valid)
            {
                var ap = new PanelAutoflame(this.configurationbasefolder, "AUTOFLAME" + c.Index, c);
                ap.OutsideEvents += Sp_Fire;
                ap.StartUp(fakemode);
                abstractpanels = new List<AbstractPanel>(abstractpanels) { ap };
            }

            ln("Autoflame multi-IP: started " + valid.Count + " connection(s)");
        }

        // One panel instance named after the panel type. Subscribed before
        // StartUp so the driver's start-up messages reach the log and client.
        private void StartSinglePanel(string identifier)
        {
            AbstractPanel ap = getpanel(identifier);
            ap.OutsideEvents += Sp_Fire;
            ap.StartUp(fakemode);
            abstractpanels = new List<AbstractPanel>(abstractpanels) { ap };
        }

        private void StartTaktisConnections(List<TaktisConnectionSettings> conns)
        {
            // Licence cap first: connections beyond the licensed maximum are
            // refused loudly, in [ConnectionN] order, so a mis-licensed site
            // reads as an event-log error rather than a silently dead panel.
            // An ABSENT key caps at 1, not unlimited (Richard, 2026-08-18):
            // every existing licence lacks the key, and a single-panel site
            // must not gain panels just by adding [ConnectionN] ini entries —
            // multiple IPs need James's key actually granted.
            int cap = EffectiveMaxIpConnections("TaktisMaxIpConnections", out string capSource);
            ln("Taktis licence: " + cap + " connection(s) allowed (" + capSource + ")");
            // Validate BEFORE capping — an invalid entry must not consume a
            // licensed slot (a broken Connection1 used to waste a slot and
            // leave a licensed panel refused). Standalone entries need a
            // usable, UNIQUE EFFECTIVE AMX identity (PanelNumber + resolved
            // offset): raw-number uniqueness both missed genuine collisions
            // (1+100 and 101+0 are the same AMX node 101) and refused
            // legitimate configs (1+0 and 1+100 are different panels).
            var standaloneAmxNodes = new HashSet<int>();
            var valid = new List<TaktisConnectionSettings>();
            foreach (var c in conns)
            {
                if (c.Standalone)
                {
                    if (c.PanelNumber < 1)
                    {
                        ln("Taktis Connection" + c.Index + " (" + c.IPAddress + ") is Standalone but has no PanelNumber — connection not started", EventLogEntryType.Error);
                        continue;
                    }
                    int amxNode = c.PanelNumber + c.Offset;
                    if (!standaloneAmxNodes.Add(amxNode))
                    {
                        ln("Taktis Connection" + c.Index + " (" + c.IPAddress + ") lands on AMX node " + amxNode
                            + " (PanelNumber " + c.PanelNumber + " + Offset " + c.Offset + ") which another standalone connection already owns — connection not started", EventLogEntryType.Error);
                        continue;
                    }
                }
                valid.Add(c);
            }

            if (valid.Count > cap)
            {
                var refused = valid.Skip(cap).ToList();
                valid = valid.Take(cap).ToList();
                ln("Taktis licence: " + (refused.Count + valid.Count) + " valid IP connection(s) configured but the licence allows "
                    + cap + " — refused: "
                    + string.Join(", ", refused.Select(c => "Connection" + c.Index + " (" + c.IPAddress + ")")),
                    EventLogEntryType.Error);
                // Keep the sibling set aligned with what actually runs.
                standaloneAmxNodes = new HashSet<int>(
                    valid.Where(c => c.Standalone).Select(c => c.PanelNumber + c.Offset));
            }

            // Cap each network connection's claim range so two live networks
            // never both answer the same control: explicit MaxPanels wins,
            // otherwise the range ends where the next network's offset begins.
            foreach (var c in valid.Where(c => !c.Standalone))
            {
                if (c.MaxPanels > 0)
                {
                    c.NodeCeiling = c.Offset + c.MaxPanels;
                }
                else
                {
                    var next = valid.Where(o => !o.Standalone && o != c && o.Offset > c.Offset)
                                    .Select(o => (int?)o.Offset).Min();
                    c.NodeCeiling = next ?? 0;
                }
                if (c.NodeCeiling > 0)
                    ln("Taktis Connection" + c.Index + " (network, offset " + c.Offset + ") claims AMX nodes "
                        + (c.Offset + 1) + ".." + c.NodeCeiling);
            }

            foreach (var c in valid)
            {
                string identifier = "TAKTIS" + c.Index;
                var ap = new PanelTaktis(this.configurationbasefolder, identifier, c);
                // Network connections must not also act on controls addressed
                // to a standalone sibling's effective AMX identity (standalone
                // instances ignore the set — they claim exactly their own).
                ap.SiblingStandaloneAmxNodes = standaloneAmxNodes;
                ap.StartUp(fakemode);
                ap.OutsideEvents += Sp_Fire;

                if (this.fakemode > 0)
                {
                    ln("Opened Fake " + identifier + " Mode " + fakemode);
                    faketimers.Add(new System.Threading.Timer(fake_timer, identifier, kfakefireinitialwakeseconds * 1000, kfaketimertickseconds * 1000));
                }

                abstractpanels = new List<AbstractPanel>(abstractpanels) { ap };
            }

            ln("Taktis multi-IP: started " + valid.Count + " connection(s) ("
                + valid.Count(c => c.Standalone) + " standalone, " + valid.Count(c => !c.Standalone) + " network)");
        }


        // Derive DebugLog from the ini. Called at init and again on
        // SETTINGSRELOAD / SETTINGSSAVE so the client's Debug tick takes
        // effect without a service restart (Ireland, 2026-10-01: the tick
        // was set, the service kept running, no log appeared).
        private void ReadDebugLogSetting(AbstractPanel apbase)
        {
            // SETUP/DataLogging is the standard key — the client's settings
            // form writes it for every serial panel. The per-panel legacy keys
            // below are honoured only when the standard key is absent, so a
            // deployed ini keeps its setting until the first save migrates it.
            string dataLogging = apbase.GetSetting<string>(ksettingsetupsection, "DataLogging");
            if (!string.IsNullOrEmpty(dataLogging))
            {
                this.DebugLog = dataLogging == "1" ||
                    dataLogging.Equals("true", StringComparison.OrdinalIgnoreCase);
            }
            else
            switch (panel)

            {
                case "ADVANCED":
                    this.DebugLog = apbase.GetSetting<bool>(ksettingmainsection, "DesignTime");
                    break;
                case "EMAIL":
                    this.DebugLog = apbase.GetSetting<bool>(ksettingmainsection, "Debug");
                    break;
                case "GENT":
                case "TAKTIS":
                case "GALAXY":
                case "AUTOFLAME":
                    this.DebugLog = Convert.ToBoolean(apbase.GetSetting<int>(ksettingsetupsection, "DataLogging"));
                    break;
                case "MORLEYMAX":
                    this.DebugLog = Convert.ToBoolean(apbase.GetSetting<int>(ksettingsetupsection, "DataLoggingSet"));
                    break;
                case "MORLEYZX":
                    this.DebugLog = Convert.ToBoolean(apbase.GetSetting<int>(ksettingsetupsection, "DebugLog"));
                    break;
                case "NOTIFIER":
                    this.DebugLog = Convert.ToBoolean(apbase.GetSetting<int>(ksettingsetupsection, "DesignTime"));
                    break;
                case "PEARL":
                    this.DebugLog = Convert.ToBoolean(apbase.GetSetting<int>(ksettingsetupsection, "DesignTime"));
                    break;
                case "RSM":
                    this.DebugLog = Convert.ToBoolean(apbase.GetSetting<int>(ksettingsetupsection, "Debug"));
                    break;
                case "SYNCRO":
                case "AUTESPA":
                    this.DebugLog = Convert.ToBoolean(apbase.GetSetting<int>(ksettingsetupsection, "CreateLog"));
                    break;
                default:
                    this.DebugLog = true;
                    break;
            }
        }

        private AbstractPanel getpanel(string identifier = "")
        {
            AbstractPanel ret = null;
            switch (panel)
            {

                case "ADVANCED":
                    ret = new PanelAdvanced(this.configurationbasefolder, identifier);
                    break;

                case "EMAIL":
                    ret = new PanelEmail(this.configurationbasefolder, identifier);
                    break;

                case "AUTESPA":
                    ret = new PanelEspa(this.configurationbasefolder, identifier);
                    break;

                case "GENT":
                    ret = new PanelGent(this.configurationbasefolder, identifier);
                    break;

                case "INSPIRE":
                    ret = new PanelInspire(this.configurationbasefolder, identifier);
                    break;

                case "MORLEYMAX":
                    ret = new PanelMorleyMax(this.configurationbasefolder, identifier);
                    break;

                case "MORLEYZX":
                    ret = new PanelMorleyZX(this.configurationbasefolder, identifier);
                    break;

                case "NOTIFIER":
                    ret = new PanelNotifier(this.configurationbasefolder, identifier);
                    break;

                case "PEARL":
                    ret = new PanelPearl(this.configurationbasefolder, identifier);
                    break;

                case "RSM":
                    ret = new PanelRSM(this.configurationbasefolder, identifier);
                    break;

                case "TAKTIS":
                    ret = new PanelTaktis(this.configurationbasefolder, identifier);
                    break;

                case "GALAXY":
                    ret = new PanelGalaxy(this.configurationbasefolder, identifier);
                    break;

                case "AUTOFLAME":
                    ret = new PanelAutoflame(this.configurationbasefolder, identifier);
                    break;

                case "SYNCRO":
                    ret = new PanelSyncro(this.configurationbasefolder, identifier);
                    break;

                case "ARM":
                    ret = new PanelArm(this.configurationbasefolder, identifier);
                    break;

                default:
                    throw new Exception("Panel Undefined " + panel);
            }
            return ret;
        }

        private void startpipeserver()
        {
            try
            {
                PipeSecurity ps = new PipeSecurity();
                ps.AddAccessRule(new PipeAccessRule(
                    new SecurityIdentifier(WellKnownSidType.WorldSid, null),
                    PipeAccessRights.ReadWrite,
                    AccessControlType.Allow));

                // .NET Core dropped the PipeSecurity-aware constructor; the equivalent
                // factory lives in NamedPipeServerStreamAcl (System.IO.Pipes.AccessControl).
                pipeserversend = NamedPipeServerStreamAcl.Create(kpipenamesend, PipeDirection.InOut, 254, PipeTransmissionMode.Message, PipeOptions.Asynchronous, 0x4000, 0x400, ps);
                ln("Pipe Server Send is Started (" + kpipenamesend + ")");
            }
            catch (Exception ex)
            {
                // Log exception to Event Viewer
                EventLogger.WriteToEventLog("Service failed to start: " + ex.Message, EventLogEntryType.Error);
                throw; // optional: Windows will still show 1064
            }
        }
        private async void startpipesend()
        {
            // This method is async void: any exception that escapes it takes the whole
            // process down. Everything inside the loop is therefore guarded — a bad
            // command answers the client with an ERROR string, and pipe teardown from
            // stoppipeserver (dispose mid-await) exits the loop cleanly.
            while (pipeserversend != null)
            {
                try
                {
                    await pipeserversend.WaitForConnectionAsync();
                }
                catch (Exception ex)
                {
                    if (pipeserversend == null || ex is ObjectDisposedException || ex is NullReferenceException)
                        return; // stoppipeserver tore the pipe down under us — clean shutdown
                    ln("Pipe server wait error: " + ex.Message, EventLogEntryType.Error);
                    continue;
                }

                //receive message from client
                string strresponse = "";
                string strret;
                try
                {
                    var messagebytes = await readpipemessageasync(pipeserversend, kpiperequesttimeoutms);
                    strresponse = Encoding.UTF8.GetString(messagebytes);
                    ln("Message received from client: " + strresponse);
                    strret = handlepiperesponse(strresponse) ?? "";
                }
                catch (OperationCanceledException) when (strresponse.Length == 0)
                {
                    // A client connected and then sent nothing. This is the
                    // only server instance, so waiting on it would leave every
                    // later client command (the setup and test box forms among
                    // them) unanswered until that client closed.
                    ln("Pipe: a client connected but sent no command within " + (kpiperequesttimeoutms / 1000) + " s; dropped it so the next command is answered", EventLogEntryType.Warning);
                    try
                    {
                        if (pipeserversend?.IsConnected == true)
                            pipeserversend.Disconnect();
                    }
                    catch (Exception ex)
                    {
                        ln("Error disconnecting pipe: " + ex.Message, EventLogEntryType.Error);
                    }
                    continue;
                }
                catch (Exception ex)
                {
                    ln("Pipe command failed (" + strresponse + "): " + ex.Message, EventLogEntryType.Error);
                    strret = "ERROR: " + ex.Message;
                }
                // An empty result (e.g. a missing SETTINGSGET key) is sent as an explicit
                // sentinel: a zero-length payload is a zero-length message, which message-mode
                // pipes cannot frame reliably. The client maps the sentinel back to "".
                if (strret.Length == 0)
                    strret = kpipeemptyresult;
                //prepare some response
                byte[] response;

                try
                {
                    response = Encoding.UTF8.GetBytes(strret);
                }
                catch
                {
                    response = Array.Empty<byte>();
                }

                // Send response to the client. A missing SETTINGSGET key (and similar
                // lookups) legitimately produces an empty result. The old path wrote the
                // payload and then Disconnect()-ed immediately: for an empty payload that
                // meant a zero-length write (a no-op in message mode) followed by an
                // abrupt teardown, which races the client's message-framed read loop and
                // surfaces intermittently as a stalled read or "pipe is broken". Flushing
                // and draining before we disconnect guarantees the client has consumed the
                // (possibly empty) response first; the guarded teardown keeps a failed
                // write from corrupting the single server instance for later commands.
                try
                {
                    pipeserversend?.Write(response, 0, response.Length);
                    pipeserversend?.Flush();

                    if (pipeserversend?.IsConnected == true)
                        pipeserversend.WaitForPipeDrain();
                }
                catch (Exception ex)
                {
                    ln("Error sending response: " + ex.Message, EventLogEntryType.Error);
                }
                finally
                {
                    try
                    {
                        if (pipeserversend?.IsConnected == true)
                            pipeserversend.Disconnect();
                    }
                    catch (Exception ex)
                    {
                        ln("Error disconnecting pipe: " + ex.Message, EventLogEntryType.Error);
                    }
                }
            }
        }

        private async Task<string> sendreturnserver(string message)
        {
            using (NamedPipeClientStream pipe = new NamedPipeClientStream(".", kpipenamereturn, PipeDirection.InOut, PipeOptions.Asynchronous))
            {
                // Local pipe: a running client accepts in milliseconds. Keep
                // the no-client timeout short so a notification burst with no
                // UI doesn't back the send chain up 5 s per message.
                pipe.Connect(1000);
                pipe.ReadMode = PipeTransmissionMode.Message;

                byte[] ba = Encoding.Default.GetBytes(message);
                pipe.Write(ba, 0, ba.Length);

                // The client answers OK at once. Sends to it run one at a time
                // (sendreturncmd), so a reply that never came used to hold up
                // every later NWM:SETUPSHOW / TBSHOW for good: AMX's
                // Engineer/Inspire menu then did nothing until the client was
                // restarted (Chubb site, 2026-12-14). Give up on the reply
                // after a few seconds and say so in the log.
                byte[] result;
                try
                {
                    result = await readpipemessageasync(pipe, kpipereplytimeoutms);
                }
                catch (OperationCanceledException)
                {
                    AMXTransfer.Instance.NotifyClient("Client did not answer '" + message + "' within " + (kpipereplytimeoutms / 1000) + " s; moved on so later commands still reach it");
                    throw;
                }

                string strresponse = Encoding.Default.GetString(result);

                Console.WriteLine(DateTime.Now + ": " + "Response received from Return server: " + strresponse);

                return strresponse;
            }
        }
        private string handlepiperesponse(string strresponse)
        {
            string passedvalues = "";
            string[] partssplit = null;
            string[] parts = strresponse.Split(kpipedelim);
            if (parts.Length > 1)
            {
                partssplit = parts[1].Split(',');
                string[] values = ExtractTextBoxValues(parts[1]);
                passedvalues = string.Join(",", values); // "1,2,3,4"
            }
            string cmd = parts[0].Trim().ToUpper();
            string ret = "OK";

            if (String.IsNullOrEmpty(cmd)) return ret;
            switch (cmd)
            {
                case "SILENCE":

                    // for now alert all connected panels to silence
                    foreach (var panel in abstractpanels)
                    {
                        panel.Silence(passedvalues);
                    }

                    break;

                case "MUTEBUZZERS":

                    // for now alert all connected panels to mute buzzers
                    foreach (var panel in abstractpanels)
                    {
                        panel.MuteBuzzers(passedvalues);
                    }

                    break;

                case "RESET":

                    // for now alert all connected panels to reset
                    foreach (var panel in abstractpanels)
                    {
                        panel.Reset(passedvalues);
                    }

                    break;

                case "EVACUATE":

                    // for now alert all connected panels to evacuate
                    foreach (var panel in abstractpanels)
                    {
                        panel.Evacuate(passedvalues);
                    }

                    break;

                case "ALERT":

                    // for now alert all connected panels to evacuate
                    foreach (var panel in abstractpanels)
                    {
                        panel.Alert(passedvalues);
                    }

                    break;

                case "EVACUATENETWORK":

                    // for now alert all connected panels to evacuate
                    foreach (var panel in abstractpanels)
                    {
                        panel.EvacuateNetwork(passedvalues);
                    }

                    break;

                case "DISABLEDEVICE":

                    if (passedvalues.Length > 0)
                    {
                        foreach (var panel in abstractpanels)
                        {
                            panel.DisableDevice(passedvalues);
                        }
                    }
                    break;

                case "ENABLEDEVICE":

                    if (passedvalues.Length > 0)
                    {
                        foreach (var panel in abstractpanels)
                        {
                            panel.EnableDevice(passedvalues);
                        }
                    }

                    break;

                case "DISABLEZONE":

                    if (passedvalues.Length > 0)
                    {
                        foreach (var panel in abstractpanels)
                        {
                            panel.DisableZone(passedvalues);
                        }
                    }
                    break;

                case "ENABLEZONE":

                    if (passedvalues.Length > 0)
                    {
                        foreach (var panel in abstractpanels)
                        {
                            panel.EnableZone(passedvalues);
                        }
                    }

                    break;

                case "ANALOGUE":

                    if (passedvalues.Length > 0)
                    {
                        foreach (var panel in abstractpanels)
                        {
                            panel.Analogue(passedvalues);
                        }
                    }

                    break;

                case "GETPANELTYPE":
                    ret = panel;
                    break;

                case "RSMNODES":
                // Tier-1 read-only node snapshot for the client's RSM "Node
                // Configuration and Status" grid. JSON array, ≤255 rows. Empty
                // array if no RSM panel is active.
                {
                    PanelRSM rsm = abstractpanels.OfType<PanelRSM>().FirstOrDefault();
                    ret = rsm != null ? rsm.BuildNodeSnapshot() : "[]";
                }
                break;

                case "RSMNODE":
                // Per-node read-only properties for the client's RSM "Node
                // Properties" window (VB6 frmRSMProperties). Arg = node number
                // ("RSMNODE|5"). JSON object, or "{}" if the node/panel is
                // unknown.
                {
                    PanelRSM rsm = abstractpanels.OfType<PanelRSM>().FirstOrDefault();
                    int node = (partssplit != null && partssplit.Length >= 1)
                        ? (int.TryParse(partssplit[0].Trim(), out int n) ? n : -1)
                        : -1;
                    ret = (rsm != null && node >= 0) ? rsm.BuildNodePropertiesSnapshot(node) : "{}";
                }
                break;

                case "RSMNODEGET":
                // Trigger the Module-Options GET batch for a node so its GAK
                // replies populate the option fields the client's properties
                // window shows. Arg = node number ("RSMNODEGET|5").
                // Fire-and-forget; returns OK.
                {
                    PanelRSM rsm = abstractpanels.OfType<PanelRSM>().FirstOrDefault();
                    if (rsm != null && partssplit != null && partssplit.Length >= 1
                        && int.TryParse(partssplit[0].Trim(), out int node))
                    {
                        rsm.RequestModuleOptions(node);
                    }
                }
                break;

                case "RSMSETOPT":
                // Apply a Module-Options change to a node. Pipe-delimited so the
                // value may itself contain commas (panel-number lists):
                // RSMSETOPT|node|option|value.
                {
                    PanelRSM rsm = abstractpanels.OfType<PanelRSM>().FirstOrDefault();
                    if (rsm != null && parts.Length >= 4
                        && int.TryParse(parts[1].Trim(), out int node)
                        && int.TryParse(parts[2].Trim(), out int option))
                    {
                        rsm.SetModuleOption(node, option, parts[3]);
                    }
                }
                break;

                case "RSMRESTART":
                // Restart a node ("RSMRESTART|5").
                {
                    PanelRSM rsm = abstractpanels.OfType<PanelRSM>().FirstOrDefault();
                    if (rsm != null && partssplit != null && partssplit.Length >= 1
                        && int.TryParse(partssplit[0].Trim(), out int node))
                    {
                        rsm.RestartModule(node);
                    }
                }
                break;

                case "GETCOMMPORTSTATUS":
                    if (partssplit == null || partssplit.Length != 1) break;
                    string identifier = partssplit[0];
                    // Exact match for the serial panels (COMn) and Galaxy. The
                    // client asks for "TAKTIS" as a whole: the connections are
                    // TAKTIS1..n, so it reads connected only when every one is
                    // up, and fresh only when the quietest one is.
                    var statusPanels = abstractpanels.Where(ap => ap.Identifier == identifier).Take(1).ToList();
                    if (statusPanels.Count == 0 && identifier == "TAKTIS")
                        statusPanels = abstractpanels.Where(ap => ap is PanelTaktis).ToList();
                    // Same for several Autoflame DTIs (AUTOFLAME1..n).
                    if (statusPanels.Count == 0 && identifier == "AUTOFLAME")
                        statusPanels = abstractpanels.Where(ap => ap is PanelAutoflame).ToList();
                    if (statusPanels.Count == 0) return "ERROR";
                    DateTime lastSeen = statusPanels.Min(ap => ap.lastDataReceived);
                    ret = statusPanels.All(ap => ap.LinkIsOpen()) ? "CONNECTED" : "DISCONNECTED";
                    // Fake mode never opens a real serial port, so SerialPortIsOpen()
                    // stays false forever — but fake_timer still stamps lastDataReceived
                    // once a minute. Surface that here too so fake-mode testing (no
                    // panel hardware attached) still proves the "last message" path.
                    if (ret == "CONNECTED" || this.fakemode > 0)
                    {
                        if (lastSeen > DateTime.MinValue)
                        {
                            ret = "Data Last Received: " + lastSeen.ToString();
                        }
                    }
                    break;

                case "TEST BOX":

                    if (partssplit != null && partssplit.Length >= 4
                        && int.TryParse(partssplit[0], out int tbP1) && int.TryParse(partssplit[1], out int tbP2)
                        && int.TryParse(partssplit[2], out int tbP3) && int.TryParse(partssplit[3], out int tbP4))
                    {
                        int evnum = CSAMXSingleton.CS.MakeInputNumber(tbP2, tbP3, tbP4, tbP1, true);
                        CSAMXSingleton.CS.SendAlarmToAMX(evnum, "##TEST", "", "");
                        CSAMXSingleton.CS.FlushMessages();
                        lock (_testBoxLock)
                        {
                            _testBoxRaised.Add(evnum & 0x7FFFFFFF);
                        }
                    }
                    break;

                case "TEST BOX RESET":

                    if (partssplit != null && partssplit.Length >= 4
                        && int.TryParse(partssplit[0], out int trP1) && int.TryParse(partssplit[1], out int trP2)
                        && int.TryParse(partssplit[2], out int trP3) && int.TryParse(partssplit[3], out int trP4))
                    {
                        int evnum = CSAMXSingleton.CS.MakeInputNumber(trP2, trP3, trP4, trP1, false);
                        CSAMXSingleton.CS.SendResetToAMX(evnum, "##TEST", "", "");
                        CSAMXSingleton.CS.FlushMessages();
                        lock (_testBoxLock)
                        {
                            _testBoxRaised.Remove(evnum);
                        }
                    }
                    break;

                case "TEST BOX RESET ALL":
                {
                    // Reset every test input this service has raised and not yet
                    // reset, the way the VB Galaxy test box's Reset All walked its
                    // event history and wrote an off event for each one still on
                    // (SupportGalaxy.bas ClearEventsHistory). Returns the count so
                    // the client can show what it cleared.
                    int[] pending;
                    lock (_testBoxLock)
                    {
                        pending = _testBoxRaised.ToArray();
                        _testBoxRaised.Clear();
                    }
                    foreach (int evnum in pending)
                    {
                        CSAMXSingleton.CS.SendResetToAMX(evnum, "##TEST", "", "");
                    }
                    if (pending.Length > 0)
                    {
                        CSAMXSingleton.CS.FlushMessages();
                    }
                    ret = pending.Length.ToString();
                    break;
                }

                case "SETTINGSGET":
                    if (partssplit == null || partssplit.Length != 2) break;
                    {
                        string section = partssplit[0];
                        string key = partssplit[1];

                        ret = SettingsSingleton.Instance(panel).GetSetting<string>(section, key);
                    }
                    break;

                case "SETTINGSGETKEYSINSECTION":
                    if (partssplit == null || partssplit.Length != 1) break;
                    {
                        string section = partssplit[0];
                        ret = SettingsSingleton.Instance(panel).GetSettingsKeysInSection(section);
                    }
                    break;

                case "SETTINGSGETSECTIONS":
                    ret = SettingsSingleton.Instance(panel).GetSettingSections();
                    break;

                case "SETTINGSSET":
                    if (partssplit == null || partssplit.Length != 3) break;
                    {
                        string section = partssplit[0];
                        string key = partssplit[1];
                        string value = partssplit[2];
                        SettingsSingleton.Instance(panel).SetSetting(section, key, value);
                    }
                    break;

                case "SETTINGSDELETE":
                    if (partssplit == null || partssplit.Length != 2) break;
                    {
                        string section = partssplit[0];
                        string key = partssplit[1];
                        SettingsSingleton.Instance(panel).RemoveSetting(section, key);
                    }
                    break;

                case "SETTINGSSAVE":
                    SettingsSingleton.Instance(panel).SaveSettings();
                    // The client's Setup Save is SETTINGSSET + SETTINGSSAVE with
                    // no reload, so the Debug tick is picked up here.
                    ReadDebugLogSetting(abstractpanels.FirstOrDefault() ?? getpanel());
                    foreach (AbstractPanel ap in abstractpanels)
                    {
                        try { ap?.SettingsSaved(); }
                        catch (Exception ex) { Console.WriteLine(DateTime.Now + ": SettingsSaved failed: " + ex.Message); }
                    }
                    break;

                case "SERVICERESTART":
                    init_service();
                    break;

                case "SETTINGSRELOAD":
                    SettingsSingleton.Instance(panel).ReLoadSettings();
                    ReadDebugLogSetting(abstractpanels.FirstOrDefault() ?? getpanel());
                    break;

                case "GETPANELHANDSHAKE":
                    ret = abstractpanels.FirstOrDefault()?.NumHeartbeats.ToString() ?? "0";
                    break;

                case "GETPANELNUMMESSAGES":
                    ret = abstractpanels.FirstOrDefault()?.NumMessages.ToString() ?? "0";
                    break;

                case "GETVERSIONS":
                {
                    string svcVer = Assembly.GetEntryAssembly()
                        .GetCustomAttribute<AssemblyFileVersionAttribute>().Version;
                    string panVer = abstractpanels.FirstOrDefault()?.PanelVersion ?? "1.0.0.0";
                    ret = svcVer + "|" + panVer;
                }
                break;

                case "READLICENSEDMAXIPCONNECTIONS":

                    int cap = EffectiveMaxIpConnections(
                        panel == "AUTOFLAME" ? "AutoflameMaxIpConnections" : "TaktisMaxIpConnections", out _);
                    ret = cap + " Licensed Max IP Connections";
                    break;

                default:

                    ln("Pipe Message Not Handled " + cmd);
                    ret = "ERROR: Pipe Message Not Handled " + cmd;
                    break;
            }

            return ret;
        }
        private string[] ExtractTextBoxValues(string input)
        {
            // Client test forms before 1.0.0.28 sent the TextBox objects themselves
            // ("System.Windows.Forms.TextBox, Text: 1,..."): match "Text: X" and take X.
            // From 1.0.0.28 they send the plain values ("3,1,0,5"), which matched
            // nothing here and arrived as node 0, so accept both.
            var matches = Regex.Matches(input, @"Text:\s*(\d+)");
            if (matches.Count > 0)
                return matches.Cast<Match>().Select(m => m.Groups[1].Value).ToArray();
            return input.Split(',').Select(v => v.Trim()).ToArray();
        }
        // Reads one pipe message, giving up after timeoutms. Both ends open
        // their pipes Asynchronous, so cancelling really stops the read (a
        // plain Read waits for ever, and one quiet peer then wedged the pipe).
        // Throws OperationCanceledException on timeout.
        private static async Task<byte[]> readpipemessageasync(PipeStream pipe, int timeoutms)
        {
            if (!pipe.IsConnected) return Array.Empty<byte>();
            using (var cts = new CancellationTokenSource(timeoutms))
            using (var ms = new MemoryStream())
            {
                byte[] buffer = new byte[2048];
                do
                {
                    int readbytes = await pipe.ReadAsync(buffer, 0, buffer.Length, cts.Token).ConfigureAwait(false);
                    if (readbytes == 0) break; // far end closed
                    ms.Write(buffer, 0, readbytes);
                }
                while (!pipe.IsMessageComplete);

                return ms.ToArray();
            }
        }

        private void stoppipeserver()
        {
            if (pipeserversend != null)
            {
                ln("Pipe Server Send is stopping...");
                pipeserversend.Close();
                pipeserversend.Dispose();
                pipeserversend = null;
            }
        }
        #endregion

        #region constructors
        public DraxService()
        {
            InitializeComponent();
            EventLogger.Mirror = (message, type) => ln(message, type);
        }
        #endregion

        #region public methods
        public void Run(string[] args)
        {
            this.DebugLog = true;
            this.args = args;

            // singular for
            //
            // panel = ConfigurationManager.AppSettings["Panels"].Trim().ToUpper();

            // Base folder must be known before panel detection so PersistPanelToConfig can run.
            // A missing or empty Configuration key defaults to the folder the
            // exe runs from — the installer puts each instance's exe in its
            // own folder (C:\AMX1 root, NWM2..4 subfolders), so the install
            // location IS the base folder on any drive, no path hard-coded
            // (Mike, 2026-08-11: sites exist on other drives). An explicit
            // key still wins for non-standard layouts.
            string configuredbase = ConfigurationManager.AppSettings["Configuration"]?.Trim();
            configurationbasefolder = !string.IsNullOrEmpty(configuredbase)
                ? configuredbase
                : AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);

            // Base folder + Temp exist BEFORE the panel gate below: a dormant
            // (UNCONFIGURED) instance refuses to start, but AMX must still
            // have somewhere to drop Current.Nwm or a later licence change
            // could never self-configure this instance.
            if (!Directory.Exists(configurationbasefolder))
            {
                Directory.CreateDirectory(configurationbasefolder);
            }
            Directory.CreateDirectory(Path.Combine(configurationbasefolder, "Temp"));

            string panelencrypted = ConfigurationManager.AppSettings["Panels"].Trim();
            if (panelencrypted.Length < 20)
            {
                // Config has no valid panel — try to detect from Current.Nwm written by AMX.
                string detected = DetectPanelFromCurrentNwm();
                if (detected != null)
                {
                    panel = detected;
                    PersistPanelToConfig(panel);
                    EventLogger.WriteToEventLog("Panel auto-detected from Current.Nwm: " + panel, EventLogEntryType.Information);
                }
                else
                {
                    panel = "Unknown";
                    // Deliberate dormant-instance behaviour, not only an error
                    // case: freshly installed instances are stamped with a
                    // blank Panels value (Product.wxs StampPanelsBlank) so a
                    // service that nobody has configured refuses to run.
                    EventLogger.WriteToEventLog(
                        "Panel type not configured for instance " + AMXTransfer.ReadConfiguredInstanceNumber()
                        + " (and not detectable from Current.Nwm) — the service stays stopped until AMX writes"
                        + " the licence panel type into DraxTechnology.dll.config or an engineer sets the Panels key.",
                        EventLogEntryType.Error);
                    if (Elements.isService)
                    {
                        // Fail the start visibly. Continuing used to leave the SCM
                        // showing Running for a service that never started a panel
                        // (getpanel() threw "Panel Undefined" and OnStart swallowed it).
                        ExitCode = 1064; // ERROR_EXCEPTION_IN_SERVICE
                        Stop();
                    }
                    else
                    {
                        Console.Error.WriteLine("Panel type not configured for instance "
                            + AMXTransfer.ReadConfiguredInstanceNumber()
                            + " (and not detectable from Current.Nwm) — cannot start until it is.");
                    }
                    return;
                }
            }
            else
            {
                panel = AesDecryptor.DecryptOpenSSLCtr(panelencrypted, "");
            }

            if (!Directory.Exists(configurationbasefolder))
            {
                Directory.CreateDirectory(configurationbasefolder);
            }
            if (!firstruncheck()) return;

            // determine if we are in a fake mode
            fakemode = Convert.ToInt32(ConfigurationManager.AppSettings["FakeMode"].Trim());

            string longbar = "".PadRight(48, '-');

            string msg = " " + kappname + " Started  ";
            string shortbar = "".PadRight((longbar.Length - msg.Length) / 2, '-');
            title(longbar);

            title(shortbar + msg + shortbar);
            title(longbar);

            if (args.Length > 0)
            {
                try
                {


                }
                catch
                { }
            }
            else
            {
                EventLogger.WriteToEventLog("No Command Line Args", EventLogEntryType.Warning);
            }

            kvp(DateTime.Now + ": Version", Assembly.GetEntryAssembly().GetCustomAttribute<AssemblyFileVersionAttribute>().Version);
            kvp(DateTime.Now + ": Panel", panel);
            kvp(DateTime.Now + ": Configuration", this.configurationbasefolder);
            kvp(DateTime.Now + ": Current.Nwm", CURRENTNWMDATAFILE);
            if (!Elements.isService)
            {
                title("Interactive Session");
                Console.Title = kappname;
            }
            if (fakemode > 0)
            {
                title("Fake Mode");
            }

            pad();

            AbstractPanel apbase = getpanel();
            ReadDebugLogSetting(apbase);
            // OutsideEvents must subscribe on the singleton, not a fresh instance —
            // earlier code instantiated a throwaway AMXTransfer just to add the
            // handler, but Run() drives Instance only, so Sp_Log was silently
            // never invoked. Fixed 2026-05-23.
            AMXTransfer.Instance.OutsideEvents += Sp_Log;
            // Label the AMX "started" system-history line with the configured panel
            // (title-cased, e.g. "Inspire") instead of the old hardcoded "Gent".
            AMXTransfer.Instance.PanelName = CultureInfo.CurrentCulture.TextInfo.ToTitleCase((panel ?? "").ToLower());
            _ = AMXTransfer.Instance.Run(args);   // long-lived reconnect loop; fire-and-forget by design

            startpipeserver();

            if (panel != "TAKTIS" && panel != "EMAIL" && panel != "RSM" && panel != "GALAXY" && panel != "AUTOFLAME")
            {
                pad();
                dumpavailableserialports();
                pad();
            }

            startpipesend();
            CSAMXSingleton.CS.Startup(configurationbasefolder, apbase.Extension);
            CSAMXSingleton.CS.OutsideEvents += Sp_Log;

            // Bring up the parallel MQTT mirror (open head-end / Node-RED PoC).
            // No-op unless MqttEnabled is true; runs its own connect/reconnect loop and
            // cannot disturb the AMX path. Routes its lifecycle log through Sp_Log.
            MqttTransfer.Instance.OutsideEvents += Sp_Log;
            MqttTransfer.Instance.Start(panel);

            init_service();    // start the service
        }

        // Set during init_service so AMXTransfer can dispatch MTX: file contents
        // back into the live DraxService instance (which owns abstractpanels).
        public static Action<string> OnManualControlFile;

        // Set during init_service so AMXTransfer.ProcessAmxTransfer can dispatch
        // pipe-delimited AMX Graphic commands ("|"-split) into the live instance.
        public static Action<string[]> OnAmxPipeCommand;

        // Set during init_service so MqttTransfer can route controls arriving on
        // the MQTT command topic into the live instance. (topic, payload).
        public static Action<string, string> OnMqttCommand;

        /// <summary>
        /// Control arriving from the open head-end over MQTT. For the PoC the
        /// payload reuses the existing pipe-delimited control format
        /// ("ACTION|params", e.g. "SILENCE" or "DISABLEDEVICE|1,2,3"), so it
        /// drops straight into the same handlepiperesponse switch that serves the
        /// named-pipe UI and the AMX MTX path — one control routing, three
        /// transports. Never throws back into the MQTT receive callback.
        /// </summary>
        private void DispatchMqttCommand(string topic, string payload)
        {
            if (string.IsNullOrWhiteSpace(payload)) return;
            try
            {
                handlepiperesponse(payload.Trim());
            }
            catch (Exception ex)
            {
                ln("MQTT command handling failed: " + ex.Message, EventLogEntryType.Error);
            }
        }

        /// <summary>
        /// Pipe-delimited command from AMX Graphic. parts[8] is the command code,
        /// parts[9] = panel, parts[10] = loop, parts[11] = device address. These
        /// slot indices are the AMX Graphic pipe layout and are NOT the same as
        /// the legacy VB DLL.Dat indices (which apply to the binary .MTN protocol).
        /// </summary>
        public void DispatchAmxPipeCommand(string[] parts)
        {
            if (parts == null || parts.Length <= 8) return;

            string command = parts[8];
            string panelStr = parts.Length > 9 ? parts[9] : "0";
            string loopStr = parts.Length > 10 ? parts[10] : "0";
            string devStr = parts.Length > 11 ? parts[11] : "0";
            string passedvalues = panelStr + "," + loopStr + ",0," + devStr;
            string zonepv = "0,0," + panelStr + ",0";  // zone packed where AMX Graphic puts it

            try
            {
                switch (command)
                {
                    case "108": // Disable Device
                        foreach (var p in abstractpanels) p.DisableDevice(passedvalues);
                        break;
                    case "109": // Enable Device
                        foreach (var p in abstractpanels) p.EnableDevice(passedvalues);
                        break;
                    case "110": // Disable Zone
                        foreach (var p in abstractpanels) p.DisableZone(zonepv);
                        break;
                    case "111": // Enable Zone
                        foreach (var p in abstractpanels) p.EnableZone(zonepv);
                        break;
                    default:
                        ln("AMX pipe: unhandled command " + command);
                        break;
                }
            }
            catch (Exception ex)
            {
                ln("AMX pipe dispatch error: " + ex.Message);
            }
        }

        /// <summary>
        /// Decode an AMX-written .MTN file (NVM struct format) and dispatch the
        /// command to every active panel — mirrors the SILENCE/RESET/EVACUATE
        /// pattern in handlepiperesponse but driven by the file's OurType field.
        /// </summary>
        public void DispatchAmxFile(string path)
        {
            try
            {
                if (!System.IO.File.Exists(path))
                {
                    ln("MTX dispatch: file not found " + path);
                    return;
                }

                MtnRecord rec = MtnDecoder.ReadFile(path);
                ln("MTX dispatch: " + rec.ToString());

                string passedvalues = rec.AsPassedValues();

                switch (rec.OurType)
                {
                    case NwmData.EvacuateToNwm:
                        foreach (var p in abstractpanels) p.Evacuate(passedvalues);
                        break;
                    case NwmData.AlertToNwm:
                        foreach (var p in abstractpanels) p.Alert(passedvalues);
                        break;
                    case NwmData.SilenceToNwm:
                        foreach (var p in abstractpanels) p.Silence(passedvalues);
                        break;
                    case NwmData.ResetToNwm:
                        foreach (var p in abstractpanels) p.Reset(passedvalues);
                        break;
                    case NwmData.BuzzerMuteToNwm:
                        foreach (var p in abstractpanels) p.MuteBuzzers(passedvalues);
                        break;
                    case NwmData.IsolationToNwm:
                        // VB legacy: Dat(12)==0 -> Enable, !=0 -> Disable. In NVM that flag is `On`.
                        if (rec.On != 0)
                            foreach (var p in abstractpanels) p.DisableDevice(passedvalues);
                        else
                            foreach (var p in abstractpanels) p.EnableDevice(passedvalues);
                        break;
                    case NwmData.ZoneIsolateToNwm:
                    case NwmData.ZoneEnableToNwm:
                    {
                        // VB legacy: zone packed in OurEvent's node field; passedvalues for
                        // (En|Dis)ableZone is "node,loop,zone,device" so put zone in slot 2.
                        string zonepv = "0,0," + rec.EventNode + ",0";
                        if (rec.OurType == NwmData.ZoneIsolateToNwm)
                            foreach (var p in abstractpanels) p.DisableZone(zonepv);
                        else
                            foreach (var p in abstractpanels) p.EnableZone(zonepv);
                        break;
                    }
                    default:
                        ln("MTX dispatch: unhandled OurType " + (int)rec.OurType + " (" + rec.OurType + "): " + rec.FullDump());
                        break;
                }
            }
            catch (Exception ex)
            {
                ln("MTX dispatch error for " + path + ": " + ex.Message);
            }
        }

        // Serialises client-notify sends on a background chain and keeps them
        // off the calling thread: the AMX receive loop used to block up to 5 s
        // inside pipe.Connect for every NWM:/GEN:/AUT: frame when no client
        // was running, and during that stall no MAK ack could dispatch — the
        // sender's ack gate then falsely timed out and the orphan re-sender
        // could duplicate files AMX had already taken. Every caller ignores
        // the response, so the send is queued fire-and-forget; the chain
        // preserves message order to the client.
        private static Task _returnSendChain = Task.CompletedTask;
        private static readonly object _returnSendLock = new object();

        public string sendreturncmd(string cmd, string parameters = "")
        {
            string strcmd = cmd;
            if (!string.IsNullOrEmpty(parameters))
            {
                strcmd += kpipedelim + parameters;
            }

            lock (_returnSendLock)
            {
                _returnSendChain = _returnSendChain.ContinueWith(_ =>
                {
                    try
                    {
                        sendreturnserver(strcmd).GetAwaiter().GetResult();
                    }
                    catch
                    {
                        // No client connected — expected whenever the UI
                        // isn't running; never let it surface.
                    }
                }, TaskScheduler.Default);
            }

            return "";
        }

        public void Stopit()
        {
            indent = 0;
            ln("Stopping Service");
            if (panel == "RSM")
            {
                rsmStopListener();
            }
            stoppipeserver();
            // close fake timers
            if (this.fakemode > 0)
            {
                foreach (System.Threading.Timer timer in this.faketimers)
                {

                    timer.Dispose();

                }
                faketimers.Clear();
            }

            // close serial ports
            foreach (AbstractPanel ap in abstractpanels)
            {
                ap.Shutdown();
            }
            abstractpanels = new List<AbstractPanel>();

            // TCP cleanup is AMXTransfer.Instance.Stop()'s job now (the
            // shadow-field cleanup that lived here was a no-op).
            try
            {
                AMXTransfer.Instance.Stop();
            }
            catch (Exception ex)
            {
                Console.WriteLine(DateTime.Now + ": " + "Error stopping AMXTransfer: " + ex.Message);
            }

            try
            {
                MqttTransfer.Instance.Stop();
            }
            catch (Exception ex)
            {
                Console.WriteLine(DateTime.Now + ": " + "Error stopping MqttTransfer: " + ex.Message);
            }

            StopDeviceWatcher();

            ln("Stopped Service");
        }

        // Held so re-entry (SERVICERESTART calls init_service again) replaces
        // the watcher instead of stacking another live one — each leaked
        // watcher multiplied every device-change event into another concurrent
        // RescanPorts. Stopped in Stopit.
        private ManagementEventWatcher _deviceWatcher;

        private void StartDeviceWatcher()
        {
            StopDeviceWatcher();
            var watcher = new ManagementEventWatcher(
                new WqlEventQuery("SELECT * FROM Win32_DeviceChangeEvent"));
            watcher.EventArrived += (s, e) =>
            {
                // WMI callback thread — an escape here is process-fatal.
                try
                {
                    Console.WriteLine(DateTime.Now + ": " + "Device change detected. Rescanning ports...");
                    RescanPorts();
                }
                catch (Exception ex)
                {
                    EventLogger.WriteToEventLog("Device-change rescan failed: " + ex.Message, EventLogEntryType.Warning);
                }
            };
            watcher.Start();
            _deviceWatcher = watcher;
        }

        private void StopDeviceWatcher()
        {
            var old = _deviceWatcher;
            _deviceWatcher = null;
            if (old == null) return;
            try { old.Stop(); } catch { }
            try { old.Dispose(); } catch { }
        }

        private bool firstruncheck()
        {
            // The live inis sit in the AMX root (C:\AMX1), shared with AMX and
            // the legacy network managers; AbstractPanel reads them from there.
            string inifolder = amxrootfolder;
            if (!Directory.Exists(inifolder))
            {
                Directory.CreateDirectory(inifolder);
            }
            ln("Ini folder: " + inifolder);
            // Fill in any ini the root lacks. Never overwrites, so a site's
            // own settings always win. The root usually holds other ini files
            // already (AMX's own, legacy managers'), so this can't wait for an
            // empty folder the way it did when each instance had its own.
            kPanelIniNames.TryGetValue(panel, out string ownIni);
            SeedIniTemplates(inifolder, ownIni);
            // The root always holds AMX's own inis, so "any ini at all" says
            // nothing; check for this panel's. Not every panel ships a template
            // (Morley MAX/ZX, ARM), and those run on their defaults, so a
            // missing one is a warning rather than a refused start.
            if (ownIni != null && !File.Exists(Path.Combine(inifolder, ownIni + ".ini")))
            {
                ln("No " + ownIni + ".ini in " + inifolder + " — running on default settings", EventLogEntryType.Warning);
            }

            return true;
        }

        // The ini each panel type reads, as its constructor passes it to
        // AbstractPanel. Start-up needs the name before any panel exists, to
        // know which ini in this instance's NWM{n} folder belongs to it.
        // Keep in step with the panel constructors.
        private static readonly Dictionary<string, string> kPanelIniNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["ADVANCED"] = "AdvMan",
            ["EMAIL"] = "EMLMan",
            ["AUTESPA"] = "AutEspa",
            ["GENT"] = "GenMan",
            ["INSPIRE"] = "INSMan",
            ["MORLEYMAX"] = "MaxMan",
            ["MORLEYZX"] = "MorleyMan",
            ["NOTIFIER"] = "NOTMan",
            ["PEARL"] = "PRLMan",
            ["RSM"] = "RSMMan",
            ["TAKTIS"] = "TAKMan",
            ["GALAXY"] = "GalaxyMan",
            ["AUTOFLAME"] = "AflMan",
            ["SYNCRO"] = "KsfMan",
            ["ARM"] = "Arm",
        };

        private void SeedIniTemplates(string inifolder, string ownIni)
        {
            try
            {
                // Sources in priority order, first copy of a name wins:
                // 1. this panel's own ini in this instance's NWM{n} folder:
                //    builds before 1.0.0.46 read their inis from there, so
                //    settings edited since install move up to the root rather
                //    than being lost. Only its own: those builds copied every
                //    template into every NWM{n}, so on a multi-instance site
                //    the first service to start would otherwise push its blank
                //    copies of the other panels' inis up ahead of their edited
                //    ones;
                // 2. the shared template store (C:\AMX1\ini, see Product.wxs);
                // 3. the folder next to the exe, for dev/console mode, which
                //    runs straight from the build output with no NWM{n} nesting.
                var sources = new List<(string folder, string pattern)>();
                if (ownIni != null) sources.Add((configurationbasefolder, ownIni + ".ini"));
                sources.Add((Path.Combine(inifolder, "ini"), "*.ini"));
                sources.Add((Path.Combine(AppContext.BaseDirectory, "ini"), "*.ini"));
                int seeded = 0;
                foreach (var (templates, pattern) in sources)
                {
                    if (!Directory.Exists(templates)) continue;
                    if (string.Equals(Path.GetFullPath(templates).TrimEnd('\\'), Path.GetFullPath(inifolder).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) continue;
                    int fromHere = 0;
                    foreach (string src in Directory.GetFiles(templates, pattern, SearchOption.TopDirectoryOnly))
                    {
                        string dest = Path.Combine(inifolder, Path.GetFileName(src));
                        if (!File.Exists(dest))
                        {
                            File.Copy(src, dest);
                            fromHere++;
                        }
                    }
                    if (fromHere > 0)
                        ln("Seeded " + fromHere + " ini file(s) from " + templates + " into " + inifolder);
                    seeded += fromHere;
                }
            }
            catch (Exception ex)
            {
                // Best-effort — a failure here falls through to the missing-ini
                // warning rather than taking the start down.
                ln("Ini template seeding failed: " + ex.Message, EventLogEntryType.Warning);
            }
        }

        private void RescanPorts()
        {
            var availablePorts = SerialPort.GetPortNames();

            foreach (AbstractPanel panel in abstractpanels)
            {
                if (!panel.SerialPortIsOpen())
                {
                    panel.TryReconnect();
                }
            }
        }


        private async void rsmListenForConnections(CancellationToken token)
        {
            while (rsmisListening && !token.IsCancellationRequested)
            {
                try
                {
                    TcpClient client = await rsmtcpListener.AcceptTcpClientAsync();
                    _ = Task.Run(() => rsmHandleClient(client, token), token);
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (Exception)
                {
                    if (rsmisListening)
                    {
                        //AppendData($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] Error accepting connection: {ex.Message}\n");
                    }
                }
            }
        }

        private async void rsmHandleClient(TcpClient client, CancellationToken token)
        {
            string clientIP = ((IPEndPoint)client.Client.RemoteEndPoint).Address.ToString();
            PanelRSM rsmPanel = abstractpanels.OfType<PanelRSM>().FirstOrDefault();
            if (rsmPanel == null)
            {
                client.Close();
                return;
            }

            int registeredModule = 0;
            NetworkStream stream = null;
            try
            {
                stream = client.GetStream();
                byte[] buffer = new byte[4096];
                int bytesRead;

                while (!token.IsCancellationRequested && (bytesRead = await stream.ReadAsync(buffer, 0, buffer.Length, token)) > 0)
                {
                    byte[] receivedData = new byte[bytesRead];
                    Array.Copy(buffer, receivedData, bytesRead);

                    // Parse registers the stream against the module on first valid
                    // packet so outbound commands can find it.
                    byte[] ack = rsmPanel.Parse(receivedData, clientIP, stream, out int parsedModule);
                    if (parsedModule != 0) registeredModule = parsedModule;

                    if (ack != null && ack.Length > 0)
                    {
                        // Serialised with outbound commands via the module's
                        // WriteLock — a bare WriteAsync here raced TryWrite
                        // and could interleave two frames on the wire.
                        rsmPanel.WriteAck(stream, ack);
                    }
                }
            }
            catch (Exception ex)
            {
                if (!token.IsCancellationRequested && !ex.Message.Contains("forcibly closed"))
                {
                }
            }
            finally
            {
                if (registeredModule != 0 && stream != null)
                {
                    rsmPanel.UnregisterStream(registeredModule, stream);
                }
                try { stream?.Dispose(); } catch { }
                client.Close();
            }
        }

        private void rsmStopListener()
        {
            rsmisListening = false;
            rsmcancellationTokenSource?.Cancel();
            rsmtcpListener?.Stop();
        }

        #endregion

        #region protected methods
        protected override void OnStart(string[] args)
        {
            try
            {
                EventLogger.WriteToEventLog("Service is starting...", EventLogEntryType.Information);
                Run(args);
            }
            catch (Exception e)
            {
                EventLogger.WriteToEventLog(e.Message, EventLogEntryType.Error);
                Console.Error.Write(e.Message);
            }
        }

        protected override void OnStop()
        {
            try
            {
                EventLogger.WriteToEventLog("Service is Stopping...", EventLogEntryType.Information);
                Stopit();
            }
            catch (Exception e)
            {
                EventLogger.WriteToEventLog(e.Message, EventLogEntryType.Error);
                Console.Error.Write(e.Message);
            }
        }
        #endregion
    }
}
