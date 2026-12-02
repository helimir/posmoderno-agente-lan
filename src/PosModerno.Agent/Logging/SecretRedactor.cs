using System.Collections.Concurrent;

namespace PosModerno.Agent.Logging;

/// <summary>
/// El OCULTADOR de secretos.
///
/// REGLA que fija esta clase: *ni el token ni el secreto de registro llegan
/// al log*.
///
/// El log se copia, se adjunta a un ticket de soporte y se queda en un disco.
/// Un token en un log es un token robado.
///
/// El ocultador no adivina: recibe los valores concretos que son secretos en
/// esta ejecucion (el token, el secreto de registro) y los sustituye por
/// `***` en cualquier linea que se escriba.
/// </summary>
public sealed class SecretRedactor
{
    private const string Mask = "***";

    private readonly ConcurrentDictionary<string, byte> _secrets = new(StringComparer.Ordinal);

    /// <summary>
    /// Declara un valor que no puede aparecer en el log.
    /// </summary>
    public void Add(string? secret)
    {
        if (string.IsNullOrEmpty(secret))
        {
            return;
        }

        _secrets[secret] = 0;
    }

    /// <summary>
    /// Sustituye los secretos por su mascara.
    /// </summary>
    public string Redact(string? text)
    {
        if (string.IsNullOrEmpty(text) || _secrets.IsEmpty)
        {
            return text ?? string.Empty;
        }

        var result = text;

        foreach (var secret in _secrets.Keys)
        {
            result = result.Replace(secret, Mask, StringComparison.Ordinal);
        }

        return result;
    }
}
