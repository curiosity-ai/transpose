using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Transpose.Signals.Generators
{
    /// <summary>
    /// Implements the partial properties marked <c>[Signal]</c> or <c>[Memo]</c>, and every partial
    /// property of a class marked <c>[Store]</c>, over <c>Transpose.Signals.State&lt;T&gt;</c> and
    /// <c>Transpose.Signals.Computed&lt;T&gt;</c>. Each generated node is named "Type.Property", so the
    /// runtime's diagnostics say which property a node belongs to.
    /// </summary>
    [Generator(LanguageNames.CSharp)]
    public sealed class SignalsGenerator : IIncrementalGenerator
    {
        private const string SignalAttribute = "Transpose.Signals.SignalAttribute";
        private const string MemoAttribute = "Transpose.Signals.MemoAttribute";
        private const string StoreAttribute = "Transpose.Signals.StoreAttribute";

        internal static readonly DiagnosticDescriptor NotPartial = new DiagnosticDescriptor(
            "TPSSIG001", "Reactive property must be partial",
            "'{0}' is marked [{1}] but is not a partial property declaration; declare it 'partial' so the generator can implement it",
            "Transpose.Signals", DiagnosticSeverity.Error, isEnabledByDefault: true);

        internal static readonly DiagnosticDescriptor MemoHasSetter = new DiagnosticDescriptor(
            "TPSSIG002", "A [Memo] property is get-only",
            "'{0}' is marked [Memo] but declares a setter; a derived value is computed, never written",
            "Transpose.Signals", DiagnosticSeverity.Error, isEnabledByDefault: true);

        internal static readonly DiagnosticDescriptor NotAClass = new DiagnosticDescriptor(
            "TPSSIG003", "Reactive properties need a class",
            "'{0}' is declared in a struct or interface; reactive properties are supported in classes and records only",
            "Transpose.Signals", DiagnosticSeverity.Error, isEnabledByDefault: true);

        internal static readonly DiagnosticDescriptor SignalNeedsSetter = new DiagnosticDescriptor(
            "TPSSIG004", "A [Signal] property needs a setter",
            "'{0}' is marked [Signal] but has no set or init accessor; a get-only reactive value is a [Memo]",
            "Transpose.Signals", DiagnosticSeverity.Error, isEnabledByDefault: true);

        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            var signals = context.SyntaxProvider.ForAttributeWithMetadataName(SignalAttribute,
                static (node, _) => node is PropertyDeclarationSyntax,
                static (ctx, _) => Describe((IPropertySymbol)ctx.TargetSymbol, (PropertyDeclarationSyntax)ctx.TargetNode, PropertyKind.Signal, null));

            var memos = context.SyntaxProvider.ForAttributeWithMetadataName(MemoAttribute,
                static (node, _) => node is PropertyDeclarationSyntax,
                static (ctx, _) => Describe((IPropertySymbol)ctx.TargetSymbol, (PropertyDeclarationSyntax)ctx.TargetNode, PropertyKind.Memo,
                    ctx.Attributes[0].ConstructorArguments.FirstOrDefault().Value as string));

            var stores = context.SyntaxProvider.ForAttributeWithMetadataName(StoreAttribute,
                static (node, _) => node is ClassDeclarationSyntax,
                static (ctx, _) => DescribeStore((INamedTypeSymbol)ctx.TargetSymbol));

            context.RegisterSourceOutput(signals, static (spc, model) => Emit(spc, model));
            context.RegisterSourceOutput(memos, static (spc, model) => Emit(spc, model));
            context.RegisterSourceOutput(stores, static (spc, models) =>
            {
                foreach (var model in models) Emit(spc, model);
            });
        }

        private enum PropertyKind { Signal, Memo }

        /// <summary>Everything the output depends on, as values, so the incremental pipeline can tell
        /// an unchanged property from a changed one. A diagnostic is carried as its id plus arguments.</summary>
        private sealed class PropertyModel : IEquatable<PropertyModel>
        {
            public string HintName = "";
            public string Namespace = "";
            public ImmutableArray<string> ContainingTypes = ImmutableArray<string>.Empty;
            public string TypeDisplayName = "";
            public string Modifiers = "";
            public string Type = "";
            public string Name = "";
            public bool IsStatic;
            public PropertyKind Kind;
            public string MemoMethod = "";
            public string SetterModifiers = "";
            public string SetterKeyword = "";
            public string? DiagnosticId;
            public string DiagnosticArg = "";
            public Location? Location;

            public bool Equals(PropertyModel? other) => other != null
                && HintName == other.HintName && Namespace == other.Namespace
                && ContainingTypes.SequenceEqual(other.ContainingTypes) && TypeDisplayName == other.TypeDisplayName
                && Modifiers == other.Modifiers && Type == other.Type && Name == other.Name && IsStatic == other.IsStatic
                && Kind == other.Kind && MemoMethod == other.MemoMethod && SetterModifiers == other.SetterModifiers
                && SetterKeyword == other.SetterKeyword && DiagnosticId == other.DiagnosticId
                && DiagnosticArg == other.DiagnosticArg;

            public override bool Equals(object? obj) => Equals(obj as PropertyModel);

            public override int GetHashCode() => (HintName + "|" + Type + "|" + Modifiers).GetHashCode();
        }

        private sealed class ModelList : IEquatable<ModelList>, IEnumerable<PropertyModel>
        {
            private readonly ImmutableArray<PropertyModel> _items;
            public ModelList(ImmutableArray<PropertyModel> items) { _items = items; }
            public bool Equals(ModelList? other) => other != null && _items.SequenceEqual(other._items);
            public override bool Equals(object? obj) => Equals(obj as ModelList);
            public override int GetHashCode() => _items.Length;
            public IEnumerator<PropertyModel> GetEnumerator() => ((IEnumerable<PropertyModel>)_items).GetEnumerator();
            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
        }

        private static ModelList DescribeStore(INamedTypeSymbol type)
        {
            var models = ImmutableArray.CreateBuilder<PropertyModel>();
            foreach (var member in type.GetMembers().OfType<IPropertySymbol>())
            {
                if (member.IsIndexer || member.IsImplicitlyDeclared) continue;
                // Marked properties have pipelines of their own.
                if (member.GetAttributes().Any(a => IsAttribute(a, SignalAttribute) || IsAttribute(a, MemoAttribute))) continue;
                var syntax = member.DeclaringSyntaxReferences.Select(r => r.GetSyntax()).OfType<PropertyDeclarationSyntax>()
                    .FirstOrDefault(p => IsPartialDefinition(p));
                if (syntax == null || member.SetMethod == null) continue;
                models.Add(Describe(member, syntax, PropertyKind.Signal, null));
            }
            return new ModelList(models.ToImmutable());
        }

        private static bool IsAttribute(AttributeData attribute, string metadataName)
            => attribute.AttributeClass?.ToDisplayString() == metadataName;

        /// <summary>The declaring half of a partial property: <c>partial</c>, and accessors with no
        /// bodies. The implementing half (ours) has bodies.</summary>
        private static bool IsPartialDefinition(PropertyDeclarationSyntax p)
            => p.Modifiers.Any(SyntaxKind.PartialKeyword) && p.ExpressionBody == null
               && p.AccessorList != null && p.AccessorList.Accessors.All(a => a.Body == null && a.ExpressionBody == null);

        private static PropertyModel Describe(IPropertySymbol property, PropertyDeclarationSyntax syntax, PropertyKind kind, string? memoMethod)
        {
            var model = new PropertyModel
            {
                Name = property.Name,
                Kind = kind,
                IsStatic = property.IsStatic,
                Location = syntax.Identifier.GetLocation(),
            };
            var attributeName = kind == PropertyKind.Signal ? "Signal" : "Memo";
            var containing = property.ContainingType;

            if (containing.TypeKind != TypeKind.Class)
                return Fail(model, NotAClass, property.Name);
            if (!IsPartialDefinition(syntax))
                return Fail(model, NotPartial, property.Name + "\u0001" + attributeName);
            if (kind == PropertyKind.Memo && property.SetMethod != null)
                return Fail(model, MemoHasSetter, property.Name);
            if (kind == PropertyKind.Signal && property.SetMethod == null)
                return Fail(model, SignalNeedsSetter, property.Name);

            model.Namespace = containing.ContainingNamespace.IsGlobalNamespace ? "" : containing.ContainingNamespace.ToDisplayString();
            var chain = new List<string>();
            for (var t = containing; t != null; t = t.ContainingType)
                chain.Insert(0, TypeHeader(t));
            model.ContainingTypes = chain.ToImmutableArray();
            model.TypeDisplayName = containing.Name;
            model.Type = property.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat
                .AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier));
            model.Modifiers = syntax.Modifiers.ToString();
            model.MemoMethod = memoMethod ?? "Compute" + property.Name;
            var setter = syntax.AccessorList!.Accessors.FirstOrDefault(a =>
                a.IsKind(SyntaxKind.SetAccessorDeclaration) || a.IsKind(SyntaxKind.InitAccessorDeclaration));
            if (setter != null)
            {
                model.SetterModifiers = setter.Modifiers.ToString();
                model.SetterKeyword = setter.Keyword.Text;
            }
            model.HintName = HintName(containing) + "." + property.Name + ".g.cs";
            return model;
        }

        private static PropertyModel Fail(PropertyModel model, DiagnosticDescriptor descriptor, string arg)
        {
            model.DiagnosticId = descriptor.Id;
            model.DiagnosticArg = arg;
            return model;
        }

        private static string TypeHeader(INamedTypeSymbol type)
        {
            var keyword = type.IsRecord ? "record" : "class";
            var name = type.Name;
            if (type.TypeParameters.Length > 0)
                name += "<" + string.Join(", ", type.TypeParameters.Select(p => p.Name)) + ">";
            return (type.IsStatic ? "static " : "") + "partial " + keyword + " " + name;
        }

        private static string HintName(INamedTypeSymbol type)
        {
            var text = type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat).Replace("global::", "");
            var sb = new StringBuilder(text.Length);
            foreach (var c in text) sb.Append(char.IsLetterOrDigit(c) || c == '.' ? c : '_');
            return sb.ToString();
        }

        private static void Emit(SourceProductionContext context, PropertyModel model)
        {
            if (model.DiagnosticId != null)
            {
                var descriptor = model.DiagnosticId == NotPartial.Id ? NotPartial
                    : model.DiagnosticId == MemoHasSetter.Id ? MemoHasSetter
                    : model.DiagnosticId == SignalNeedsSetter.Id ? SignalNeedsSetter
                    : NotAClass;
                context.ReportDiagnostic(Diagnostic.Create(descriptor, model.Location, model.DiagnosticArg.Split('\u0001')));
                return;
            }

            var sb = new StringBuilder();
            sb.AppendLine("// <auto-generated/> by Transpose.Signals.Generators");
            sb.AppendLine("#nullable enable");
            if (model.Namespace.Length > 0) sb.Append("namespace ").Append(model.Namespace).AppendLine(" {");
            foreach (var header in model.ContainingTypes) sb.Append(header).AppendLine(" {");

            var staticKeyword = model.IsStatic ? "static " : "";
            var field = "__" + model.Name;
            var debugName = Literal(model.TypeDisplayName + "." + model.Name);
            if (model.Kind == PropertyKind.Signal)
            {
                var stateType = "global::Transpose.Signals.State<" + model.Type + ">";
                sb.Append("private ").Append(staticKeyword).Append("readonly ").Append(stateType).Append(' ').Append(field)
                  .Append(" = new ").Append(stateType).Append("(name: ").Append(debugName).AppendLine(");");
                sb.Append(model.Modifiers).Append(' ').Append(model.Type).Append(' ').Append(model.Name).AppendLine(" {");
                sb.Append("get => ").Append(field).AppendLine(".Value;");
                if (model.SetterModifiers.Length > 0) sb.Append(model.SetterModifiers).Append(' ');
                sb.Append(model.SetterKeyword).Append(" => ").Append(field).AppendLine(".Value = value;");
                sb.AppendLine("}");
                sb.AppendLine("/// <summary>The state behind <see cref=\"" + model.Name + "\"/>.</summary>");
                sb.Append("public ").Append(staticKeyword).Append(stateType).Append(' ').Append(model.Name).Append("State => ")
                  .Append(field).AppendLine(";");
            }
            else
            {
                var computedType = "global::Transpose.Signals.Computed<" + model.Type + ">";
                sb.Append("private ").Append(staticKeyword).Append(computedType).Append("? ").Append(field).AppendLine(";");
                sb.AppendLine("/// <summary>The computed value behind <see cref=\"" + model.Name + "\"/>.</summary>");
                sb.Append("public ").Append(staticKeyword).Append(computedType).Append(' ').Append(model.Name).Append("Computed => ")
                  .Append(field).Append(" ??= ").Append(computedType).Append(".Detached(").Append(model.MemoMethod)
                  .Append(", name: ").Append(debugName).AppendLine(");");
                sb.Append(model.Modifiers).Append(' ').Append(model.Type).Append(' ').Append(model.Name)
                  .Append(" { get => ").Append(model.Name).AppendLine("Computed.Value; }");
            }

            foreach (var _ in model.ContainingTypes) sb.AppendLine("}");
            if (model.Namespace.Length > 0) sb.AppendLine("}");
            context.AddSource(model.HintName, sb.ToString());
        }

        private static string Literal(string text) => SymbolDisplay.FormatLiteral(text, quote: true);
    }
}
