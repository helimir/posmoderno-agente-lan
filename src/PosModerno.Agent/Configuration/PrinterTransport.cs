using System.ComponentModel;
using System.Globalization;

namespace PosModerno.Agent.Configuration;

/// <summary>
/// El TRANSPORTE de un destino de impresion.
///
/// REGLA que fija este enum: *el destino es un DATO del destino de impresion
/// del servidor, y el agente solo lo aplica*.
///
/// El servidor genera los bytes y el agente los escribe: por eso el
/// transporte no dice nada del ticket, y por eso los dos escritores (TCP y
/// puerto serie) escriben EXACTAMENTE los mismos bytes.
/// </summary>
[TypeConverter(typeof(PrinterTransportConverter))]
public enum PrinterTransport
{
    /// <summary>La impresora de red: un socket TCP crudo (puerto 9100).</summary>
    Tcp = 0,

    /// <summary>
    /// La termica USB del mostrador, expuesta como un puerto COM por un
    /// driver que acepta ESC/POS en crudo.
    /// </summary>
    Com = 1,
}

/// <summary>
/// El conversor del transporte: acepta los nombres que el instalador puede
/// escribir en `appsettings.json`.
///
/// `tcp` es el nombre del research y del README; `com` es el del puerto
/// serie. `serial` se acepta como sinonimo de `com`, porque es el termino
/// que usa la documentacion del dominio.
/// </summary>
public sealed class PrinterTransportConverter : TypeConverter
{
    public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType) =>
        sourceType == typeof(string) || base.CanConvertFrom(context, sourceType);

    public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
    {
        if (value is string text)
        {
            return Parse(text);
        }

        return base.ConvertFrom(context, culture, value);
    }

    /// <summary>
    /// Convierte el nombre del transporte. Un nombre desconocido NO se
    /// inventa: es un error de configuracion y se dice.
    /// </summary>
    public static PrinterTransport Parse(string value) => value.Trim().ToLowerInvariant() switch
    {
        "tcp" => PrinterTransport.Tcp,
        "network" or "socket" => PrinterTransport.Tcp,
        "com" or "serial" => PrinterTransport.Com,
        _ => throw new AgentConfigurationException(
            $"Transport de impresora desconocido: '{value}'. Se admiten 'tcp' y 'com'."),
    };
}
