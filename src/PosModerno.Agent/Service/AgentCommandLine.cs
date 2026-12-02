namespace PosModerno.Agent.Service;

/// <summary>
/// La LINEA DE COMANDOS del agente.
///
/// REGLA que fija esta clase: *un binario, dos modos*.
///
/// Sin argumentos, o con `--console`, el agente trabaja en consola. Con
/// `install`, `uninstall`, `start`, `stop` y `status`, gestiona el servicio
/// de Windows. Con `rotate`, rota el token.
///
/// Y UN COMANDO QUE NO SE CONOCE NO SE ADIVINA: se dice el uso.
/// </summary>
public static class AgentCommandLine
{
    /// <summary>
    /// El texto de uso, que es lo que se ve cuando algo no se entiende.
    /// </summary>
    public const string Usage = """
        POS Moderno - Agente LAN de impresion

        Uso:
          PosModerno.Agent.exe [--console]     Trabaja: como servicio de Windows o en consola
          PosModerno.Agent.exe install          Instala el servicio de Windows
          PosModerno.Agent.exe uninstall        Elimina el servicio de Windows
          PosModerno.Agent.exe start            Arranca el servicio de Windows
          PosModerno.Agent.exe stop             Para el servicio de Windows
          PosModerno.Agent.exe status           Pregunta por el estado del servicio
          PosModerno.Agent.exe rotate           Rota el token del agente
          PosModerno.Agent.exe --help           Muestra esta ayuda
        """;

    /// <summary>
    /// Interpreta los argumentos.
    /// </summary>
    /// <exception cref="AgentCommandLineException">El comando no existe.</exception>
    public static AgentCommand Parse(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);

        if (args.Count == 0)
        {
            return AgentCommand.Console;
        }

        var argument = args[0].Trim();

        return argument.ToLowerInvariant() switch
        {
            "--console" or "console" => AgentCommand.Console,
            "install" => AgentCommand.Install,
            "uninstall" => AgentCommand.Uninstall,
            "start" => AgentCommand.Start,
            "stop" => AgentCommand.Stop,
            "status" => AgentCommand.Status,
            "rotate" => AgentCommand.Rotate,
            "--help" or "-h" or "help" => AgentCommand.Help,
            _ => throw new AgentCommandLineException(
                $"Comando desconocido: '{args[0]}'.{Environment.NewLine}{Environment.NewLine}{Usage}"),
        };
    }
}
