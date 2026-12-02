namespace PosModerno.Agent.Agent;

/// <summary>
/// La espera de verdad.
/// </summary>
public sealed class SystemAsyncDelay : IAsyncDelay
{
    /// <inheritdoc />
    public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken) =>
        delay <= TimeSpan.Zero ? Task.CompletedTask : Task.Delay(delay, cancellationToken);
}
