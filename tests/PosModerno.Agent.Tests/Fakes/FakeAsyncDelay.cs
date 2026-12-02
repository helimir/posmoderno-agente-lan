namespace PosModerno.Agent.Tests.Fakes;

/// <summary>
/// El doble de la ESPERA.
///
/// REGLA que fija este doble: *las pruebas no esperan de verdad*.
///
/// La espera creciente del long-poll se comprueba con este doble: la prueba
/// ve QUE esperas se pidieron, y en el orden, sin tardar un segundo por cada
/// reintento.
/// </summary>
public sealed class FakeAsyncDelay : PosModerno.Agent.Agent.IAsyncDelay
{
    /// <summary>Los tiempos que se han pedido, en orden.</summary>
    public List<TimeSpan> Waits { get; } = [];

    /// <summary>Cuantas esperas se permiten antes de cortar el bucle.</summary>
    public int MaxWaits { get; set; } = int.MaxValue;

    public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
        Waits.Add(delay);

        if (Waits.Count >= MaxWaits)
        {
            throw new DelayLimitReachedException();
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// La espera ha cumplido su turno: la prueba corta aqui.
    /// </summary>
    public sealed class DelayLimitReachedException : Exception
    {
    }
}
