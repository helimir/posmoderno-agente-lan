namespace PosModerno.Agent.Service;

/// <summary>
/// El RESULTADO de un comando de servicio.
/// </summary>
/// <param name="Success">Si el comando salio bien.</param>
/// <param name="Message">Lo que se le dice a quien lo lanzo.</param>
/// <param name="ExitCode">El codigo de salida.</param>
public sealed record ServiceCommandResult(bool Success, string Message, int ExitCode);
