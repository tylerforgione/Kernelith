using System.Collections.Generic;
using System.Linq;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Kernelith.Generator;

internal static class KernelParser
{
    private const string KernelAttributeName = "Kernelith.KernelAttribute";
    private static readonly EquatableArray<DiagnosticInfo> NoDiagnostics = new([]);

    public static KernelResult Parse(GeneratorAttributeSyntaxContext ctx)
    {
        if (ctx.TargetSymbol is not IMethodSymbol method || method.ContainingType is not { } type)
            return new KernelResult(null, NoDiagnostics);   // unreachable given the predicate

        var diagnostics = new List<DiagnosticInfo>();
        Location at = ((MethodDeclarationSyntax)ctx.TargetNode).Identifier.GetLocation();

        if (!method.IsStatic)
            diagnostics.Add(DiagnosticInfo.Create(KernelDiagnostics.MustBeStatic, at, method.Name));
        if (method.IsGenericMethod)
            diagnostics.Add(DiagnosticInfo.Create(KernelDiagnostics.GenericNotSupported, at, method.Name));
        if (type.ContainingType is not null)
            diagnostics.Add(DiagnosticInfo.Create(KernelDiagnostics.NestedTypeNotSupported, at, type.Name));
        if (type.IsGenericType)
            diagnostics.Add(DiagnosticInfo.Create(KernelDiagnostics.GenericTypeNotSupported, at, type.Name));
        if (!IsPartialType(type))
            diagnostics.Add(DiagnosticInfo.Create(KernelDiagnostics.TypeMustBePartial, at, type.Name));
        if (CountKernelsNamed(type, method.Name) > 1)
            diagnostics.Add(DiagnosticInfo.Create(KernelDiagnostics.DuplicateKernelName, at, method.Name));

        AttributeData attr = ctx.Attributes[0];
        int groupSize = 256;
        foreach (KeyValuePair<string, TypedConstant> arg in attr.NamedArguments)
        {
            if (arg.Key == "GroupSize" && arg.Value.Value is int value) { groupSize = value; break; }
        }
        if (groupSize is < 1 or > 1024)
        {
            Location attrAt = attr.ApplicationSyntaxReference?.GetSyntax().GetLocation() ?? at;
            diagnostics.Add(DiagnosticInfo.Create(KernelDiagnostics.InvalidGroupSize, attrAt, groupSize.ToString()));
        }

        if (diagnostics.Count > 0)
            return new KernelResult(null, new EquatableArray<DiagnosticInfo>(diagnostics.ToArray()));

        string? ns = type.ContainingNamespace is { IsGlobalNamespace: false } n ? n.ToDisplayString() : null;
        return new KernelResult(new KernelModel(ns, type.Name, method.Name, groupSize), NoDiagnostics);
    }

    private static bool IsPartialType(INamedTypeSymbol type) =>
        type.DeclaringSyntaxReferences.Any(r =>
            r.GetSyntax() is TypeDeclarationSyntax decl && decl.Modifiers.Any(SyntaxKind.PartialKeyword));

    private static int CountKernelsNamed(INamedTypeSymbol type, string name) =>
        type.GetMembers(name).OfType<IMethodSymbol>().Count(m =>
            m.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == KernelAttributeName));
}