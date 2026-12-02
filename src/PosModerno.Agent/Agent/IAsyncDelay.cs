namespace PosModerno.Agent.Agent;

/// <summary>
/// La ESPERA.
///
/// REGLA que fija esta interfaz: *esperar tambien es una prueba*.
///
/// La espera creciente del long-poll se comprueba con un doble: la prueba ve
/// QUE esperas se pidieron, y en que orden, sin tardar un segundo por cada
/// reintento.
/// </summary>
public interface IAsyncDelay
{
    /// <summary>Espera el tiempo indicado.</summary>
    Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken);
}
