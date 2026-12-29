namespace BudsBar.Protocol;

/// <summary>Message ids of the Galaxy Buds serial protocol that this app uses.</summary>
public static class MsgId
{
    public const byte Ack = 0x42;
    public const byte NoiseMonitor = 0x49;
    public const byte StatusUpdated = 0x60;
    public const byte ExtendedStatusUpdated = 0x61;
    public const byte VoiceCommands = 0x64;
    public const byte AutoPause = 0x6C;
    public const byte CallPathControl = 0x6E;
    public const byte AncWithOneEarbud = 0x6F;
    public const byte NoiseControlUpdated = 0x77;
    public const byte NoiseControl = 0x78;
    public const byte PinchHoldNoiseCycle = 0x79;
    public const byte DetectConversations = 0x7A;
    public const byte DetectConversationsDuration = 0x7B;
    public const byte AncLevel = 0x83;
    public const byte AmbientVolume = 0x84;
    public const byte Equalizer = 0x86;
    public const byte ManagerInfo = 0x88;
    public const byte CustomEqualizer = 0x89;
    public const byte Sidetone = 0x8B;
    public const byte StereoBalance = 0x8F;
    public const byte Gestures = 0x90;
    public const byte PinchHoldAction = 0x92;
    public const byte FindStart = 0xA0;
    public const byte FindStop = 0xA1;
    public const byte SeamlessConnection = 0xAF;
    public const byte AdaptiveVolume = 0xD9;
    public const byte AdaptiveEq = 0xDA;
    public const byte SirenDetect = 0xDE;
}
