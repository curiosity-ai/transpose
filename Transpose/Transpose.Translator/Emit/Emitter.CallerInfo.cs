using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Transpose.Translator;

/// <summary>
/// Caller-information parameters: <c>[CallerMemberName]</c>, <c>[CallerLineNumber]</c>,
/// <c>[CallerFilePath]</c> and <c>[CallerArgumentExpression]</c>.
///
/// <para>
/// C# fills an omitted argument for such a parameter <b>at the call site</b>: the value depends on the
/// caller (its member name, its line, the source text of another argument), so the callee cannot work
/// it out. The emitter used to leave every omitted trailing optional off the JavaScript call and let the
/// callee apply its declared default, which for these parameters is the placeholder (<c>null</c>,
/// <c>0</c>) rather than the value C# passes. Roslyn has already computed the value: an omitted
/// caller-info argument is an <see cref="IArgumentOperation"/> of kind
/// <see cref="ArgumentKind.DefaultValue"/> whose value is the constant the caller supplies. This reads
/// those constants, keyed by parameter index, and <c>EmitArguments</c> passes them as if they had been
/// written, filling any hole before them with <c>void 0</c> so other omitted optionals still take the
/// callee's default.
/// </para>
///
/// <para>
/// <c>[CallerFilePath]</c> is the absolute path of the source file on the build machine, as in .NET.
/// </para>
/// </summary>
public sealed partial class Emitter
{
    private static readonly string[] CallerInfoAttributes =
    {
        "System.Runtime.CompilerServices.CallerMemberNameAttribute",
        "System.Runtime.CompilerServices.CallerLineNumberAttribute",
        "System.Runtime.CompilerServices.CallerFilePathAttribute",
        "System.Runtime.CompilerServices.CallerArgumentExpressionAttribute",
    };

    private static bool IsCallerInfoParameter(IParameterSymbol p)
    {
        if (!p.IsOptional) return false;
        foreach (var a in p.GetAttributes())
        {
            var name = a.AttributeClass?.ToDisplayString();
            if (name is null) continue;
            foreach (var c in CallerInfoAttributes)
                if (name == c) return true;
        }
        return false;
    }

    /// <summary>
    /// The JavaScript literal of every caller-info argument the call omitted, indexed by the parameter's
    /// position in <paramref name="method"/>, or null when there is none (the common case, decided
    /// without asking Roslyn for the call's operation tree).
    /// </summary>
    private string?[]? CallerInfoArguments(ArgumentListSyntax argList, IMethodSymbol? method)
    {
        if (method is null || method.Parameters.Length <= argList.Arguments.Count && !HasNamedArgument(argList))
            return null;

        var any = false;
        foreach (var p in method.Parameters)
            if (IsCallerInfoParameter(p)) { any = true; break; }
        if (!any) return null;

        if (argList.Parent is null) return null;
        var arguments = _model.GetOperation(argList.Parent) switch
        {
            IInvocationOperation inv => inv.Arguments,
            IObjectCreationOperation oc => oc.Arguments,
            _ => default,
        };
        if (arguments.IsDefaultOrEmpty) return null;

        string?[]? result = null;
        foreach (var arg in arguments)
        {
            if (arg.ArgumentKind != ArgumentKind.DefaultValue || arg.Parameter is null) continue;
            if (!IsCallerInfoParameter(arg.Parameter)) continue;
            var constant = arg.Value.ConstantValue;
            if (!constant.HasValue) continue;

            // The operation's parameter belongs to the bound method; a reduced extension call reaches
            // here with the reduced form (no `this` parameter), so match by name rather than ordinal.
            var idx = ParameterIndex(method, arg.Parameter.Name);
            if (idx < 0) continue;
            result ??= new string?[method.Parameters.Length];
            result[idx] = ConstantLiteral(constant.Value, method.Parameters[idx].Type);
        }
        return result;
    }

    private static bool HasNamedArgument(ArgumentListSyntax argList)
    {
        foreach (var a in argList.Arguments)
            if (a.NameColon is not null) return true;
        return false;
    }

    /// <summary>Index of the last non-null entry, or -1.</summary>
    private static int LastIndexOfValue(string?[]? values)
    {
        if (values is null) return -1;
        for (var i = values.Length - 1; i >= 0; i--)
            if (values[i] is not null) return i;
        return -1;
    }

    /// <summary>
    /// Whether a call whose argument list follows something already written (an extension receiver,
    /// a base call's <c>this</c>) has anything to emit after it: a written argument, or an omitted
    /// caller-info one. Those call sites write the separating comma themselves.
    /// </summary>
    private bool HasArgumentsToEmit(ArgumentListSyntax argList, IMethodSymbol? method)
        => argList.Arguments.Count > 0 || CallerInfoArguments(argList, method) is not null;
}
