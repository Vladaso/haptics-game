using NUnit.Framework;

// Unit tests for the safety-critical and gameplay haptic logic in HapticMath.
public class HapticMathTests
{
    private const float HardwareMaxGain = 0.15f; // mirrors HapticDriver.HardwareMaxGain

    // ── ClampGain: actuator burn-out protection ──────────────────────────────

    [Test]
    public void ClampGain_WithinRange_ReturnsRequested()
    {
        Assert.AreEqual(0.1f, HapticMath.ClampGain(0.1f, HardwareMaxGain), 1e-6f);
    }

    [Test]
    public void ClampGain_AboveMax_IsCappedAtMax()
    {
        // A caller asking for full power must never exceed the hardware ceiling.
        Assert.AreEqual(HardwareMaxGain, HapticMath.ClampGain(1.0f, HardwareMaxGain), 1e-6f);
    }

    [Test]
    public void ClampGain_ExactlyAtMax_ReturnsMax()
    {
        Assert.AreEqual(HardwareMaxGain, HapticMath.ClampGain(HardwareMaxGain, HardwareMaxGain), 1e-6f);
    }

    [Test]
    public void ClampGain_Negative_ReturnsZero()
    {
        Assert.AreEqual(0f, HapticMath.ClampGain(-0.5f, HardwareMaxGain), 1e-6f);
    }

    // ── Normalise01: divide-by-zero safe normalisation ───────────────────────

    [Test]
    public void Normalise01_HalfOfMax_ReturnsHalf()
    {
        Assert.AreEqual(0.5f, HapticMath.Normalise01(50f, 100f), 1e-6f);
    }

    [Test]
    public void Normalise01_ZeroMax_ReturnsZero_NoDivideByZero()
    {
        Assert.AreEqual(0f, HapticMath.Normalise01(50f, 0f), 1e-6f);
    }

    [Test]
    public void Normalise01_AboveMax_ClampsToOne()
    {
        Assert.AreEqual(1f, HapticMath.Normalise01(150f, 100f), 1e-6f);
    }

    [Test]
    public void Normalise01_BelowZero_ClampsToZero()
    {
        Assert.AreEqual(0f, HapticMath.Normalise01(-10f, 100f), 1e-6f);
    }

    // ── DirectionToChannel: damage direction → body channel ──────────────────

    [Test]
    public void DirectionToChannel_FromFront_ReturnsChest()
    {
        Assert.AreEqual(HapticBodyChannels.Chest, HapticMath.DirectionToChannel(0f, 0f, 1f));
    }

    [Test]
    public void DirectionToChannel_FromBehind_ReturnsBack()
    {
        Assert.AreEqual(HapticBodyChannels.Back, HapticMath.DirectionToChannel(0f, 0f, -1f));
    }

    [Test]
    public void DirectionToChannel_FromRightBelow_ReturnsFootBHeel()
    {
        Assert.AreEqual(HapticBodyChannels.FootBHeel, HapticMath.DirectionToChannel(1f, -0.5f, 0f));
    }

    [Test]
    public void DirectionToChannel_FromLeftBelow_ReturnsFootAHeel()
    {
        Assert.AreEqual(HapticBodyChannels.FootAHeel, HapticMath.DirectionToChannel(-1f, -0.5f, 0f));
    }

    [Test]
    public void DirectionToChannel_Ambiguous_DefaultsToChest()
    {
        // Side-on hit, level height: no clear front/back/foot — defaults to Chest.
        Assert.AreEqual(HapticBodyChannels.Chest, HapticMath.DirectionToChannel(1f, 0f, 0f));
    }
}
