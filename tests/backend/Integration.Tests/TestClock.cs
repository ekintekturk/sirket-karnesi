namespace SirketKarnesi.Integration.Tests;

/// <summary>A clock the test moves. Only the application's own times follow it.</summary>
public sealed class TestClock : TimeProvider
{
    private TimeSpan _offset;

    public override DateTimeOffset GetUtcNow() => System.GetUtcNow() + _offset;

    public void Advance(TimeSpan by) => _offset += by;
}
