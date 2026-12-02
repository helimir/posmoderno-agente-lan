using PosModerno.Agent.Service;

namespace PosModerno.Agent.Tests.Service;

/// <summary>
/// La LINEA DE COMANDOS del agente.
///
/// REGLA que fija este fichero: *un binario, dos modos*.
///
/// El mismo ejecutable se instala como servicio de Windows y se ejecuta en
/// consola para que el tecnico pueda depurar. Y ademas hay comandos de
/// servicio (instalar, arrancar, parar) y uno de rotacion del token.
///
/// Y UN COMANDO QUE NO SE CONOCE NO SE ADIVINA: se dice cual es el uso.
/// </summary>
public sealed class AgentCommandLineTests
{
    [Fact(DisplayName = "sin argumentos, el agente se ejecuta en consola")]
    public void Without_arguments_the_agent_runs_in_the_console()
    {
        Assert.Equal(AgentCommand.Console, AgentCommandLine.Parse([]));
    }

    [Fact(DisplayName = "con --console, el agente se ejecuta en consola")]
    public void With_console_the_agent_runs_in_the_console()
    {
        Assert.Equal(AgentCommand.Console, AgentCommandLine.Parse(["--console"]));
    }

    [Theory]
    [InlineData("install", AgentCommand.Install)]
    [InlineData("uninstall", AgentCommand.Uninstall)]
    [InlineData("start", AgentCommand.Start)]
    [InlineData("stop", AgentCommand.Stop)]
    [InlineData("status", AgentCommand.Status)]
    [InlineData("rotate", AgentCommand.Rotate)]
    public void The_service_commands_are_recognised(string argument, AgentCommand expected)
    {
        Assert.Equal(expected, AgentCommandLine.Parse([argument]));
    }

    [Fact(DisplayName = "un comando que no se conoce no se adivina: se dice cual es el uso")]
    public void An_unknown_command_is_not_invented()
    {
        var exception = Assert.Throws<AgentCommandLineException>(() => AgentCommandLine.Parse(["imprimir"]));

        Assert.Contains("--console", exception.Message, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "la ayuda se pide con --help")]
    public void The_help_is_asked_with_help()
    {
        Assert.Equal(AgentCommand.Help, AgentCommandLine.Parse(["--help"]));
        Assert.Equal(AgentCommand.Help, AgentCommandLine.Parse(["-h"]));
    }
}
