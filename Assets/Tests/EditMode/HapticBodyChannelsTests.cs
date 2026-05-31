using NUnit.Framework;

// Guards the physical channel wiring map. If a constant is changed by accident,
// damage/footstep haptics would fire on the wrong actuator — these tests lock the
// indices that the hardware is soldered to.
public class HapticBodyChannelsTests
{
    [Test]
    public void Channels_HaveExpectedIndices()
    {
        Assert.AreEqual(0, HapticBodyChannels.Back);
        Assert.AreEqual(1, HapticBodyChannels.Chest);
        Assert.AreEqual(2, HapticBodyChannels.FootAHeel);
        Assert.AreEqual(3, HapticBodyChannels.FootAToe);
        Assert.AreEqual(4, HapticBodyChannels.FootBHeel);
        Assert.AreEqual(5, HapticBodyChannels.FootBToe);
    }

    [Test]
    public void Channels_AreUnique()
    {
        int[] all =
        {
            HapticBodyChannels.Back,
            HapticBodyChannels.Chest,
            HapticBodyChannels.FootAHeel,
            HapticBodyChannels.FootAToe,
            HapticBodyChannels.FootBHeel,
            HapticBodyChannels.FootBToe,
        };
        CollectionAssert.AllItemsAreUnique(all);
    }
}
