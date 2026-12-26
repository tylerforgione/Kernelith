using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Kernelith.Generator;

[Generator]
public sealed class KernelGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        IncrementalValuesProvider<KernelResult> kernels = context.SyntaxProvider.ForAttributeWithMetadataName(
            "Kernelith.KernelAttribute",
            predicate: static (node, _) => node is MethodDeclarationSyntax,
            transform: static (ctx, _) => KernelParser.Parse(ctx)
        );

        context.RegisterSourceOutput(kernels, static (spc, result) =>
        {
            foreach (DiagnosticInfo info in result.Diagnostics)
                spc.ReportDiagnostic(info.ToDiagnostic());

            if (result.Model is { } model)
                spc.AddSource(model.HintName, model.Render());
        });
    }
}