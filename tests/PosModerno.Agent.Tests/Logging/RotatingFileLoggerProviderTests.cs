using Microsoft.Extensions.Logging;
using PosModerno.Agent.Logging;

namespace PosModerno.Agent.Tests.Logging;

/// <summary>
/// El LOG del agente.
///
/// REGLA que fija este fichero: *el log es un log y nunca lleva el token*.
///
/// Va a un fichero rotado, con fecha, y se puede leer cuando algo va mal.
/// Y el token y el secreto de registro NUNCA aparecen en el: un log se
/// copia, se adjunta a un ticket de soporte y se queda en un disco.
///
/// Y LA ROTACION: el fichero no crece sin limite, porque un log que se
/// llena el disco para la caja es un fallo de operacion.
/// </summary>
public sealed class RotatingFileLoggerProviderTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "posmoderno-agente-tests",
        Guid.NewGuid().ToString("N"));

    public RotatingFileLoggerProviderTests() => Directory.CreateDirectory(_directory);

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }

        GC.SuppressFinalize(this);
    }

    [Fact(DisplayName = "el log se escribe en un fichero con fecha y nivel")]
    public void The_log_is_written_to_a_file_with_the_date_and_the_level()
    {
        var path = Path.Combine(_directory, "agente.log");

        using var provider = new RotatingFileLoggerProvider(path, 1024 * 1024, LogLevel.Information);
        var logger = provider.CreateLogger("Prueba");

        logger.LogInformation("El agente esta vivo");

        var content = File.ReadAllText(path);

        Assert.Contains("El agente esta vivo", content, StringComparison.Ordinal);
        Assert.Contains("INF", content, StringComparison.Ordinal);
        Assert.Contains("Prueba", content, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "el token NUNCA se escribe en el log")]
    public void The_token_is_never_written_to_the_log()
    {
        var path = Path.Combine(_directory, "agente.log");
        var redactor = new SecretRedactor();
        redactor.Add("el-token-en-claro");

        using var provider = new RotatingFileLoggerProvider(path, 1024 * 1024, LogLevel.Information, redactor);
        var logger = provider.CreateLogger("Prueba");

        logger.LogInformation("Se usa el token {Token} para hablar", "el-token-en-claro");

        var content = File.ReadAllText(path);

        Assert.DoesNotContain("el-token-en-claro", content, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "el log rota cuando llega al tamano maximo")]
    public void The_log_rotates_when_it_reaches_the_maximum_size()
    {
        var path = Path.Combine(_directory, "agente.log");

        using var provider = new RotatingFileLoggerProvider(path, 200, LogLevel.Information);
        var logger = provider.CreateLogger("Prueba");

        for (var i = 0; i < 20; i++)
        {
            logger.LogInformation("Linea numero {Line} con un texto razonablemente largo", i);
        }

        var files = Directory.GetFiles(_directory, "agente*.log");

        Assert.True(files.Length > 1, "El log deberia haber rotado.");
        Assert.True(new FileInfo(path).Length <= 400, "El fichero actual no deberia pasar del maximo.");
    }

    [Fact(DisplayName = "un nivel por debajo del minimo no se escribe")]
    public void A_level_below_the_minimum_is_not_written()
    {
        var path = Path.Combine(_directory, "agente.log");

        using var provider = new RotatingFileLoggerProvider(path, 1024 * 1024, LogLevel.Warning);
        var logger = provider.CreateLogger("Prueba");

        logger.LogInformation("Esto no se escribe");
        logger.LogWarning("Esto si");

        var content = File.ReadAllText(path);

        Assert.DoesNotContain("Esto no se escribe", content, StringComparison.Ordinal);
        Assert.Contains("Esto si", content, StringComparison.Ordinal);
    }
}
