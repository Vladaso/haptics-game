using NUnit.Framework;

// QuestStatus values are persisted (save data) and synced over the network, so their
// underlying integer values must stay stable. These tests fail loudly if anyone reorders
// the enum, which would silently corrupt saved/replicated quest state.
public class QuestStatusTests
{
    [Test]
    public void QuestStatus_HasStableUnderlyingValues()
    {
        Assert.AreEqual(0, (int)QuestStatus.NotStarted);
        Assert.AreEqual(1, (int)QuestStatus.Active);
        Assert.AreEqual(2, (int)QuestStatus.Completed);
    }
}
