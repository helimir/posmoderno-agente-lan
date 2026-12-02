namespace PosModerno.Agent.Agent;

/// <summary>
/// La ESPERA CRECIENTE.
///
/// REGLA que fija esta clase: *un fallo del servidor se reintenta esperando
/// cada vez un poco mas*.
///
/// Empieza en un segundo y dobla hasta el tope: 1 s, 2 s, 4 s, 8 s, 16 s, y
/// de ahi al tope. Es la espera de un long-poll que se corta: el servidor
/// esta vivo pero la conexion no, y reintentar sin esperar seria un bucle.
///
/// Y EL TOPE: 30 segundos, el mismo tope que el long-poll del servidor. Un
/// agente que espera mas de lo que el servidor espera no tiene sentido.
/// </summary>
public sealed class Backoff
{
    /// <summary>La primera espera.</summary>
    public static readonly TimeSpan Initial = TimeSpan.FromSeconds(1);

    /// <summary>La espera mas larga.</summary>
    public static readonly TimeSpan Maximum = TimeSpan.FromSeconds(30);

    private TimeSpan _current = Initial;

    /// <summary>
    /// Devuelve la siguiente espera y la hace crecer.
    /// </summary>
    public TimeSpan Next()
    {
        var wait = _current;

        var next = TimeSpan.FromTicks(_current.Ticks * 2);

        _current = next > Maximum ? Maximum : next;

        return wait;
    }

    /// <summary>
    /// Vuelve a la primera espera: la ultima peticion fue bien.
    /// </summary>
    public void Reset() => _current = Initial;
}
