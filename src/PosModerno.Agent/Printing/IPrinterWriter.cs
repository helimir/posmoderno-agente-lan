namespace PosModerno.Agent.Printing;

/// <summary>
/// El CONTRATO de escritura.
///
/// REGLA que fija esta interfaz: *el escritor recibe BYTES y no sabe nada del
/// ticket*.
///
/// El servidor genera el ticket y lo congela: el corte del papel viaja
/// DENTRO de los bytes (`GS V 65`). Un escritor que compusiera, recortara o
/// reordenara el ticket estaria fuera de specification.
///
/// Y POR ESO HAY DOS ESCRITORES: el de red (TCP) y el de puerto serie (COM).
/// Escriben los MISMOS bytes; lo unico que cambia es como llegan.
/// </summary>
public interface IPrinterWriter
{
    /// <summary>
    /// Escribe los bytes tal cual, en el orden en que vienen.
    /// </summary>
    /// <param name="payload">Los bytes del ticket, ya verificados.</param>
    /// <param name="cancellationToken">La cancelacion.</param>
    Task WriteAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken);
}
