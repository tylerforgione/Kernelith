using Microsoft.CodeAnalysis;

namespace Kernelith.Generator;

internal static class KernelDiagnostics
{
    private const string Category = "Kernelith";

    private static DiagnosticDescriptor Error(string id, string title, string message) =>
        new(id, title, message, Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor MustBeStatic =
        Error("KL0001", "Kernel must be static", "Kernel '{0}' must be static");
    public static readonly DiagnosticDescriptor GenericNotSupported =
        Error("KL0002", "Generic kernels are not supported", "Kernel '{0}' cannot be generic");
    public static readonly DiagnosticDescriptor NestedTypeNotSupported =
        Error("KL0003", "Kernel class cannot be nested", "Class '{0}' contains kernels and cannot be nested inside another type");
    public static readonly DiagnosticDescriptor GenericTypeNotSupported =
        Error("KL0004", "Kernel class cannot be generic", "Class '{0}' contains kernels and cannot be generic");
    public static readonly DiagnosticDescriptor TypeMustBePartial =
        Error("KL0005", "Kernel class must be partial", "Class '{0}' contains kernels and must be declared partial");
    public static readonly DiagnosticDescriptor DuplicateKernelName =
        Error("KL0006", "Duplicate kernel name", "More than one kernel in this class is named '{0}'");
    public static readonly DiagnosticDescriptor InvalidGroupSize =
        Error("KL0007", "Invalid group size", "GroupSize {0} is out of range; it must be between 1 and 1024");
}