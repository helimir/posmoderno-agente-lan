using PosModerno.Agent.Configuration;

namespace PosModerno.Agent.Tests.Configuration;

/// <summary>
/// La POLITICA del canal del agente.
///
/// REGLA que fija este fichero: *el trafico en claro solo se permite hacia el
/// LOOPBACK, y solo si el ENTORNO o la configuracion lo permiten*.
///
/// El loopback es `localhost`, `127.0.0.1` y `::1`: el trafico no sale de la
/// maquina, y el token no viaja por la red. Cualquier otro host en `http://`
/// es un error, y el mensaje es el de siempre.
///
/// Y EL ENTORNO manda por defecto: en `Development` la excepcion esta
/// permitida (para poder probar contra el servidor de desarrollo), y en
/// cualquier otro entorno no lo esta (una caja no habla en claro).
/// </summary>
public sealed class ServerEndpointPolicyTests
{
    [Theory(DisplayName = "el loopback se reconoce: localhost, 127.0.0.0/8 y ::1")]
    [InlineData("http://localhost:8000", true)]
    [InlineData("http://LOCALHOST:8000", true)]
    [InlineData("http://localhost.:8000", true)]
    [InlineData("http://127.0.0.1:8000", true)]
    [InlineData("http://127.0.0.2:8000", true)]
    [InlineData("http://[::1]:8000", true)]
    [InlineData("http://192.168.1.10:8000", false)]
    [InlineData("http://pos.ejemplo.com:8000", false)]
    [InlineData("http://localhost.evil.com:8000", false)]
    [InlineData("https://localhost:8000", false)]
    public void The_loopback_is_recognised(string url, bool expected)
    {
        var uri = new Uri(url);

        Assert.Equal(expected, ServerEndpointPolicy.IsInsecureLoopback(uri));
    }

    [Fact(DisplayName = "el entorno de desarrollo es el que permite la excepcion por defecto")]
    public void The_development_environment_allows_the_exception_by_default()
    {
        var server = new ServerOptions { BaseUrl = "http://localhost:8000", StoreId = 1 };

        Assert.True(ServerEndpointPolicy.AllowsInsecureLoopback(server, "Development"));
        Assert.False(ServerEndpointPolicy.AllowsInsecureLoopback(server, "Production"));
        Assert.False(ServerEndpointPolicy.AllowsInsecureLoopback(server, null));
    }

    [Fact(DisplayName = "la configuracion manda sobre el entorno: se puede apagar en desarrollo")]
    public void The_configuration_wins_over_the_environment()
    {
        var apagada = new ServerOptions
        {
            BaseUrl = "http://localhost:8000",
            StoreId = 1,
            AllowInsecureLoopback = false,
        };

        var encendida = new ServerOptions
        {
            BaseUrl = "http://localhost:8000",
            StoreId = 1,
            AllowInsecureLoopback = true,
        };

        Assert.False(ServerEndpointPolicy.AllowsInsecureLoopback(apagada, "Development"));
        Assert.True(ServerEndpointPolicy.AllowsInsecureLoopback(encendida, "Production"));
    }

    [Fact(DisplayName = "la excepcion solo se aplica si la URL es http hacia el loopback")]
    public void The_exception_only_applies_to_http_towards_the_loopback()
    {
        var server = new ServerOptions { BaseUrl = "http://localhost:8000", StoreId = 1 };

        Assert.True(ServerEndpointPolicy.TryResolveInsecureLoopback(server, "Development", out var loopback));
        Assert.Equal("localhost", loopback.Host);

        // El https no es una excepcion: es la regla.
        var segura = new ServerOptions { BaseUrl = "https://localhost:8000", StoreId = 1 };

        Assert.False(ServerEndpointPolicy.TryResolveInsecureLoopback(segura, "Development", out _));

        // Y el http a otro host tampoco.
        var otro = new ServerOptions { BaseUrl = "http://192.168.1.10:8000", StoreId = 1 };

        Assert.False(ServerEndpointPolicy.TryResolveInsecureLoopback(otro, "Development", out _));
    }
}
