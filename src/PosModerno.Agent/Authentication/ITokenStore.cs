namespace PosModerno.Agent.Authentication;

/// <summary>
/// El ALMACEN del token en reposo.
///
/// REGLA que fija esta interfaz: *el token en reposo se protege, y el agente
/// no sabe como*.
///
/// El nucleo (el transporte, el journal, los escritores) no depende de DPAPI:
/// depende de esta interfaz. Asi el mismo nucleo se prueba en Ubuntu con un
/// doble, y en Windows con la implementacion de verdad.
/// </summary>
public interface ITokenStore
{
    /// <summary>
    /// Devuelve la credencial guardada, o `null` si el agente todavia no se
    /// ha registrado.
    /// </summary>
    Task<AgentCredentials?> LoadAsync(CancellationToken cancellationToken);

    /// <summary>Guarda la credencial, cifrada.</summary>
    Task SaveAsync(AgentCredentials credentials, CancellationToken cancellationToken);

    /// <summary>
    /// Borra la credencial del disco. El agente se queda sin token y sin
    /// poder hablar con el servidor.
    /// </summary>
    Task ClearAsync(CancellationToken cancellationToken);
}
