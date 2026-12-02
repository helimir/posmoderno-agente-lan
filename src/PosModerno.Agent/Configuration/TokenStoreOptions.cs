namespace PosModerno.Agent.Configuration;

/// <summary>
/// El ALMACEN del token en reposo.
///
/// REGLA que fija esta clase: *el token en reposo se protege con DPAPI*, por
/// usuario o por maquina. En el disco, en claro, no.
/// </summary>
public sealed class TokenStoreOptions
{
    /// <summary>
    /// El ambito de DPAPI: `LocalMachine` (el defecto, para un servicio que
    /// corre como maquina) o `CurrentUser`.
    /// </summary>
    public string Scope { get; set; } = "LocalMachine";

    /// <summary>
    /// Donde vive el fichero cifrado. Vacio = `{DataDirectory}/token.dat`.
    /// </summary>
    public string? Path { get; set; }
}
