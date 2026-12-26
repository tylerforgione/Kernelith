using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace Kernelith.Generator;

internal sealed record DiagnosticInfo(DiagnosticDescriptor Descriptor, string FilePath,
                                      TextSpan Span, LinePositionSpan LineSpan, string Arg)
{
    public static DiagnosticInfo Create(DiagnosticDescriptor descriptor, Location location, string arg) =>
        new(descriptor, location.SourceTree?.FilePath ?? "", location.SourceSpan, location.GetLineSpan().Span, arg);

    public Diagnostic ToDiagnostic() =>
        Diagnostic.Create(Descriptor, Location.Create(FilePath, Span, LineSpan), Arg);
}