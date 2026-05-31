// Body-mapped channel constants for the 6-channel haptic rig.
//
// Wiring (per project owner):
//   0 = Back              1 = Chest
//   2 = Foot A heel       3 = Foot A toe
//   4 = Foot B heel       5 = Foot B toe
//
// "Foot A" and "Foot B" are whichever shoe each pair is plugged into —
// swap the constants below if the mapping is reversed in practice.
public static class HapticBodyChannels
{
    public const int Back     = 0;
    public const int Chest    = 1;
    public const int FootAHeel = 2;
    public const int FootAToe  = 3;
    public const int FootBHeel = 4;
    public const int FootBToe  = 5;
}
