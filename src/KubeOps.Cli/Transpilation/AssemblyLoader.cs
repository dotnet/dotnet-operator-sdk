// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information.

using System.CommandLine;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;

using k8s.Models;

using KubeOps.Abstractions.Entities;
using KubeOps.Abstractions.Entities.Attributes;
using KubeOps.Abstractions.Rbac;
using KubeOps.Operator.Web.Webhooks;
using KubeOps.Operator.Web.Webhooks.Admission.Mutation;
using KubeOps.Operator.Web.Webhooks.Admission.Validation;
using KubeOps.Operator.Web.Webhooks.Conversion;
using KubeOps.Transpiler;

using Microsoft.AspNetCore.Mvc;
using Microsoft.Build.Locator;
using Microsoft.CodeAnalysis.MSBuild;

using Spectre.Console;

namespace KubeOps.Cli.Transpilation;

/// <summary>
/// AssemblyLoader.
/// </summary>
internal static partial class AssemblyLoader
{
    private static readonly ConditionalWeakTable<MetadataLoadContext, IInheritedAttributeResolver>
        InheritedAttributeResolvers = new();

    private static readonly ConditionalWeakTable<MetadataLoadContext, OperatorWatchScope>
        OperatorWatchScopes = new();

    private static readonly string CliDirectory =
        AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);

    static AssemblyLoader()
    {
        MSBuildLocator.RegisterDefaults();
    }

    /// <summary>
    /// Returns the Roslyn-based resolver associated with a context loaded by this loader, used to
    /// recover inherited attribute property values without executing user code. Falls back to
    /// reflection-based resolution for contexts not created here.
    /// </summary>
    /// <param name="context">The context previously created by <see cref="ForProject"/> or <see cref="ForSolution"/>.</param>
    /// <returns>The resolver for inherited attribute property values.</returns>
    public static IInheritedAttributeResolver GetInheritedAttributeResolver(
        this MetadataLoadContext context)
        => InheritedAttributeResolvers.TryGetValue(context, out var resolver)
            ? resolver
            : ReflectionInheritedAttributeResolver.Default;

    public static OperatorWatchScope GetOperatorWatchScope(this MetadataLoadContext context) =>
        OperatorWatchScopes.TryGetValue(context, out var scope)
            ? scope
            : OperatorWatchScope.ClusterWide;

    public static Task<MetadataLoadContext> ForProjectOrSolution(
        IAnsiConsole console,
        [NotNull] FileInfo? file,
        ParseResult parseResult)
        => file switch
        {
            { Extension: ".csproj", Exists: true } => ForProject(
                console,
                file,
                parseResult.GetValue(Options.TargetFramework)),
            { Extension: ".sln" or ".slnx", Exists: true } => ForSolution(
                console,
                file,
                parseResult.GetValue(Options.SolutionProjectRegex),
                parseResult.GetValue(Options.TargetFramework)),
            { Exists: false } => throw new FileNotFoundException($"The file {file.Name} does not exist."),
            _ => throw new NotSupportedException("Only *.csproj, *.sln, and *.slnx files are supported."),
        };

    public static Task<MetadataLoadContext> ForProject(
        IAnsiConsole console,
        FileInfo projectFile,
        string? targetFramework = null)
        => console.Status().StartAsync($"Compiling {projectFile.Name}...", async _ =>
        {
            targetFramework ??= "latest";

            console.MarkupLineInterpolated($"Compile project [aqua]{projectFile.FullName}[/].");
            console.MarkupLineInterpolated($"[grey]With Target Platform:[/] {targetFramework}");

            using var workspace = MSBuildWorkspace.Create();
            workspace.SkipUnrecognizedProjects = true;
            workspace.LoadMetadataForReferencedProjects = true;
            console.WriteLine("Load project.");
            var openedProject = await workspace.OpenProjectAsync(projectFile.FullName);

            var project = SelectTargetFrameworks(
                    workspace.CurrentSolution.Projects.Where(p => p.FilePath == openedProject.FilePath),
                    targetFramework)
                .FirstOrDefault().Project
                ?? throw new InvalidOperationException(
                    $"The project {projectFile.Name} does not target the framework {targetFramework}.");
            console.MarkupLine("[green]Project loaded.[/]");
            console.WriteLine("Load compilation context.");
            var compilation = await project.GetCompilationAsync();
            console.MarkupLine("[green]Compilation context loaded.[/]");
            if (compilation is null)
            {
                throw new AggregateException("Compilation could not be found.");
            }

            using var assemblyStream = new MemoryStream();
            console.WriteLine("Start compilation.");
            switch (compilation.Emit(assemblyStream))
            {
                case { Success: false, Diagnostics: var diag }:
                    throw new AggregateException(
                        $"Compilation failed: {diag.Aggregate(new StringBuilder(), (sb, d) => sb.AppendLine(d.ToString()))}");
            }

            console.MarkupLine("[green]Compilation successful.[/]");
            console.WriteLine();
            var mlc = new MetadataLoadContext(
                new PathAssemblyResolver(project.MetadataReferences.Select(m => m.Display ?? string.Empty)
                    .Concat(new[] { typeof(object).Assembly.Location })));
            mlc.LoadFromByteArray(assemblyStream.ToArray());

            InheritedAttributeResolvers.AddOrUpdate(
                mlc, new RoslynInheritedAttributeResolver(new[] { compilation }));
            OperatorWatchScopes.AddOrUpdate(
                mlc, OperatorWatchScopeDiscovery.Discover(new[] { compilation }));

            return mlc;
        });

    public static Task<MetadataLoadContext> ForSolution(
        IAnsiConsole console,
        FileInfo slnFile,
        Regex? projectFilter = null,
        string? targetFramework = null)
        => console.Status().StartAsync($"Compiling {slnFile.Name}...", async _ =>
        {
            projectFilter ??= DefaultRegex();
            targetFramework ??= "latest";

            console.MarkupLineInterpolated($"Compile solution [aqua]{slnFile.FullName}[/].");
#pragma warning disable RCS1097
            console.MarkupLineInterpolated($"[grey]With project filter:[/] {projectFilter.ToString()}");
#pragma warning restore RCS1097
            console.MarkupLineInterpolated($"[grey]With Target Platform:[/] {targetFramework}");

            using var workspace = MSBuildWorkspace.Create();
            workspace.SkipUnrecognizedProjects = true;
            workspace.LoadMetadataForReferencedProjects = true;
            console.WriteLine("Load solution.");
            var solution = await workspace.OpenSolutionAsync(slnFile.FullName);
            console.MarkupLine("[green]Solution loaded.[/]");

            var assemblies = await Task.WhenAll(SelectTargetFrameworks(solution.Projects, targetFramework)
                .Where(p => projectFilter.IsMatch(p.Name))
                .Select(async p =>
                {
                    console.MarkupLineInterpolated(
                        p.TargetFramework.Length > 0
                            ? (FormattableString)$"Load compilation context for [aqua]{p.Name}[/] [grey]{p.TargetFramework}[/]."
                            : (FormattableString)$"Load compilation context for [aqua]{p.Name}[/].");

                    var compilation = await p.Project.GetCompilationAsync();
                    console.MarkupLineInterpolated($"[green]Compilation context loaded for {p.Name}.[/]");
                    if (compilation is null)
                    {
                        throw new AggregateException("Compilation could not be found.");
                    }

                    await using var assemblyStream = new MemoryStream();
                    console.MarkupLineInterpolated(
                        p.TargetFramework.Length > 0
                            ? (FormattableString)$"Start compilation for [aqua]{p.Name}[/] [grey]{p.TargetFramework}[/]."
                            : (FormattableString)$"Start compilation for [aqua]{p.Name}[/].");
                    switch (compilation.Emit(assemblyStream))
                    {
                        case { Success: false, Diagnostics: var diag }:
                            throw new AggregateException(
                                $"Compilation failed: {diag.Aggregate(new StringBuilder(), (sb, d) => sb.AppendLine(d.ToString()))}");
                    }

                    console.MarkupLineInterpolated($"[green]Compilation successful for {p.Name}.[/]");
                    return (Assembly: assemblyStream.ToArray(),
                        Refs: p.Project.MetadataReferences.Select(m => m.Display ?? string.Empty),
                        Compilation: compilation);
                }));

            console.WriteLine();
            var mlc = new MetadataLoadContext(
                new PathAssemblyResolver(assemblies.SelectMany(a => a.Refs)
                    .Concat(new[] { typeof(object).Assembly.Location }).Distinct()));
            foreach (var assembly in assemblies)
            {
                mlc.LoadFromByteArray(assembly.Assembly);
            }

            InheritedAttributeResolvers.AddOrUpdate(
                mlc,
                new RoslynInheritedAttributeResolver(assemblies.Select(a => a.Compilation).ToList()));
            OperatorWatchScopes.AddOrUpdate(
                mlc,
                OperatorWatchScopeDiscovery.Discover(assemblies.Select(a => a.Compilation)));

            return mlc;
        });

    public static IEnumerable<Type> GetEntities(this MetadataLoadContext context) => context
        .GetTypesToInspect()
        .Select(t => (Type: t, Attributes: CustomAttributeData.GetCustomAttributes(t)))
        .Where(e => e.Attributes.Any(a => a.AttributeType.Name == nameof(KubernetesEntityAttribute)) &&
                    e.Attributes.All(a => a.AttributeType.Name != nameof(IgnoreAttribute)))
        .Select(e => e.Type);

    public static IEnumerable<CustomAttributeData> GetRbacAttributes(this MetadataLoadContext context) => context
        .GetTypesToInspect().SelectMany(t => t.GetInheritedCustomAttributesData<GenericRbacAttribute>()
            .Concat(t.GetInheritedCustomAttributesData<EntityRbacAttribute>()));

    public static IEnumerable<ValidationWebhook> GetValidatedEntities(this MetadataLoadContext context) => context
        .GetTypesDerivingFrom(typeof(ValidationWebhook<>))
        .Select(t => new ValidationWebhook(
            t.Type,
            context.ToEntityMetadata(t.Entity).Metadata,
            context.GetWebhookPath(t.Type, new ValidationWebhookAttribute(t.Entity).Uri)));

    public static IEnumerable<MutationWebhook> GetMutatedEntities(this MetadataLoadContext context) => context
        .GetTypesDerivingFrom(typeof(MutationWebhook<>))
        .Select(t => new MutationWebhook(
            t.Type,
            context.ToEntityMetadata(t.Entity).Metadata,
            context.GetWebhookPath(t.Type, new MutationWebhookAttribute(t.Entity).Uri)));

    public static IEnumerable<ConversionWebhook> GetConvertedEntities(this MetadataLoadContext context) => context
        .GetTypesDerivingFrom(typeof(ConversionWebhook<>))
        .Select(t =>
        {
            var metadata = context.ToEntityMetadata(t.Entity).Metadata;
            return new ConversionWebhook(
                metadata,
                context.GetWebhookPath(t.Type, CreateConversionWebhookAttribute(metadata).Uri));
        });

    /// <summary>
    /// Returns the route the operator registers the webhook at, like <c>WebhookServiceBase.GetWebhookUri</c>: the
    /// route of the webhook attribute on the class or a base class, otherwise the template of its <c>[Route]</c>.
    /// Without either, <paramref name="defaultUri"/> is used.
    /// </summary>
    private static string GetWebhookPath(this MetadataLoadContext context, Type webhook, Uri defaultUri)
    {
        // The webhook attributes derive from RouteAttribute; the list starts with the attributes of the class itself.
        var routes = webhook.GetInheritedCustomAttributesData<RouteAttribute>().ToList();
        var route = routes.Find(a => a.AttributeType.GetInterfaces().Any(i => i.Name == nameof(IWebhookAttribute)))
                    ?? routes.FirstOrDefault();

        if (route is null)
        {
            return defaultUri.OriginalString;
        }

        return context.GetRoute(route) ?? throw new InvalidOperationException(
            $"The route of the webhook {webhook.Name} cannot be read from its attribute {route.AttributeType.Name}. " +
            "Use [ValidationWebhook], [MutationWebhook], [ConversionWebhook] or [Route] with a template.");
    }

    /// <summary>
    /// Returns the route of a known route attribute, or null for another one. The webhook attributes are created from
    /// their arguments, so they build the route as at runtime. The conversion webhook attribute resolves an entity type
    /// with runtime reflection, which fails for a type of the <see cref="MetadataLoadContext"/>; its group and plural
    /// name are resolved here instead.
    /// </summary>
    private static string? GetRoute(this MetadataLoadContext context, CustomAttributeData attribute)
        => (attribute.AttributeType.Name, attribute.ConstructorArguments) switch
        {
            (nameof(ValidationWebhookAttribute), [{ Value: Type entity }])
                => new ValidationWebhookAttribute(entity).Uri.OriginalString,
            (nameof(MutationWebhookAttribute), [{ Value: Type entity }])
                => new MutationWebhookAttribute(entity).Uri.OriginalString,
            (nameof(ConversionWebhookAttribute), [{ Value: string group }, { Value: string pluralName }])
                => new ConversionWebhookAttribute(group, pluralName).Uri.OriginalString,
            (nameof(ConversionWebhookAttribute), [{ Value: Type entity }])
                => CreateConversionWebhookAttribute(context.ToEntityMetadata(entity).Metadata).Uri.OriginalString,
            (nameof(RouteAttribute), [{ Value: string { Length: > 0 } template }]) => template,
            _ => null,
        };

    private static ConversionWebhookAttribute CreateConversionWebhookAttribute(EntityMetadata metadata)
        => new(metadata.Group ?? string.Empty, metadata.PluralName);

    /// <summary>
    /// Returns one variant per project: MSBuild loads a project with several target frameworks once per framework,
    /// named with the framework as suffix, e.g. <c>Operator(net10.0)</c>. The variant of
    /// <paramref name="targetFramework"/> is used, or the newest for <c>latest</c>; a project with one target
    /// framework has no suffix and is always used. The framework is not set as MSBuild property, because it would
    /// apply to referenced projects that do not target it as well.
    /// </summary>
    private static IEnumerable<(string Name, string TargetFramework, Microsoft.CodeAnalysis.Project Project)>
        SelectTargetFrameworks(IEnumerable<Microsoft.CodeAnalysis.Project> projects, string targetFramework)
        => projects
            .Select(p => (
                Name: TargetFrameworkComparer.TfmRegex().Replace(p.Name, string.Empty),
                TargetFramework: TargetFrameworkComparer.TfmRegex().Match(p.Name).Groups["tfm"].Value,
                Project: p))
            .Where(p => targetFramework == "latest"
                        || p.TargetFramework.Length == 0
                        || p.TargetFramework == targetFramework)
            .OrderByDescending(p => p.TargetFramework, new TargetFrameworkComparer())
            .GroupBy(p => p.Name)
            .Select(g => g.First());

    private static IEnumerable<(TypeInfo Type, Type Entity)> GetTypesDerivingFrom(
        this MetadataLoadContext context,
        Type openGenericBase) =>
        from type in context.GetTypesToInspect().Distinct()
        let entity = GetEntityType(type, openGenericBase)
        where entity is not null
        select (type, entity);

    /// <summary>
    /// Returns the entity type of the closest base class built from <paramref name="openGenericBase"/>, so webhooks
    /// derived from an intermediate base class are found as well. Types of the <see cref="MetadataLoadContext"/>
    /// differ from the runtime types, so the base classes are compared by name and namespace.
    /// </summary>
    private static Type? GetEntityType(Type type, Type openGenericBase)
    {
        for (var baseType = type.BaseType; baseType is not null; baseType = baseType.BaseType)
        {
            if (baseType.Name == openGenericBase.Name && baseType.Namespace == openGenericBase.Namespace)
            {
                return baseType.GenericTypeArguments[0];
            }
        }

        return null;
    }

    private static IEnumerable<TypeInfo> GetTypesToInspect(this MetadataLoadContext context) => context
        .GetAssemblies()
        .Where(a => !IsCliAssembly(a))
        .SelectMany(a => a.DefinedTypes)
        .Where(t => t is { IsInterface: false, IsAbstract: false, IsGenericType: false })
        .OrderBy(t => t.FullName, StringComparer.Ordinal);

    // Assemblies next to the CLI only end up in the context because Utilities.GetContextType falls back to
    // LoadFromAssemblyPath. Their references (e.g. Microsoft.CodeAnalysis) are not part of the
    // PathAssemblyResolver, so inspecting them throws FileNotFoundException.
    private static bool IsCliAssembly(Assembly assembly) =>
        !string.IsNullOrEmpty(assembly.Location) &&
        string.Equals(
            Path.GetDirectoryName(assembly.Location)?.TrimEnd(Path.DirectorySeparatorChar),
            CliDirectory,
            StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(".*")]
    private static partial Regex DefaultRegex();
}
