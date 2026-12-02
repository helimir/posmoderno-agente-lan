namespace PosModerno.Agent.Registration;

/// <summary>
/// El LIMPIADOR del secreto de registro.
///
/// REGLA que fija esta interfaz: *el secreto es de un solo uso y no se
/// queda en la configuracion*.
///
/// El secreto lo emite el administrador del servidor y rota en cada
/// ejecucion. El agente lo consume en el registro y despues pide que se
/// borre de donde se entrego.
/// </summary>
public interface IRegistrationSecretCleaner
{
    /// <summary>
    /// Borra el secreto de la configuracion. Devuelve si se pudo.
    /// </summary>
    Task<bool> ClearAsync(CancellationToken cancellationToken);
}
