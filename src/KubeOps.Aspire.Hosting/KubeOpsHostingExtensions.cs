// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information.

using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Nodes;

using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.DevTunnels;
using Aspire.Hosting.Dotnet;
using Aspire.Hosting.Kubernetes;
using Aspire.Hosting.Kubernetes.Resources;
using Aspire.Hosting.Pipelines;

using Microsoft.Extensions.DependencyInjection;

namespace Aspire.Hosting;

/// <summary>
/// Extension methods for adding KubeOps operator projects to a
/// <see cref="IDistributedApplicationBuilder"/>.
/// </summary>
public static class KubeOpsHostingExtensions
{
    private const string WebhookExternalUrlEnvironmentVariable = "KubeOps__Webhooks__ExternalUrl";

    /// <summary>
    /// Adds a KubeOps operator project to the distributed application model.
    /// </summary>
    /// <remarks>
    /// This is a KubeOps-flavoured wrapper around
    /// <see cref="DotnetProjectHostingExtensions.AddDotnetProject(IDistributedApplicationBuilder, string, string)"/>.
    /// It returns the standard <see cref="DotnetProjectResource"/> builder, so all the usual
    /// Aspire extensions (<c>WithReference</c>, <c>WithEnvironment</c>, <c>WaitFor</c>, ...)
    /// apply unchanged. Pair it with <c>AddKubeOpsServiceDefaults()</c> from the
    /// <c>KubeOps.Aspire</c> package in the operator project to enable telemetry and
    /// service discovery.
    /// </remarks>
    /// <param name="builder">The distributed application builder.</param>
    /// <param name="name">The resource name of the operator.</param>
    /// <param name="projectPath">
    /// The operator project file, or the directory that contains it, relative to the AppHost directory
    /// (e.g. <c>../MyOperator</c>).
    /// </param>
    /// <returns>An <see cref="IResourceBuilder{DotnetProjectResource}"/> for further configuration.</returns>
    /// <exception cref="ArgumentException">
    /// <paramref name="projectPath"/> does not resolve to a C# project (<c>.csproj</c>), the only project type the
    /// KubeOps CLI generates CRDs and manifests for.
    /// </exception>
    public static IResourceBuilder<DotnetProjectResource> AddKubeOps(
        this IDistributedApplicationBuilder builder,
        [ResourceName] string name,
        string projectPath)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(projectPath);

        var project = builder.AddDotnetProject(name, projectPath)
            .WithExplicitStart();
        var resolvedProjectPath = project.Resource.GetProjectMetadata().ProjectPath;
        if (!string.Equals(Path.GetExtension(resolvedProjectPath), ".csproj", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                $"The KubeOps operator '{name}' must be a C# project (.csproj), but '{resolvedProjectPath}' " +
                "was resolved. The KubeOps CLI only generates CRDs and manifests for C# projects.",
                nameof(projectPath));
        }

        var options = CreateDefaultManifestOptions(name);

        project.Resource.Annotations.Add(new KubeOpsPublishAnnotation(resolvedProjectPath, options));
        ConfigureStandaloneKubeOpsPublishing(project, resolvedProjectPath, options);

        return project;
    }

    /// <summary>
    /// Adds a KubeOps operator project to the distributed application model and configures its Kubernetes manifest output.
    /// </summary>
    /// <param name="builder">The distributed application builder.</param>
    /// <param name="name">The resource name of the operator.</param>
    /// <param name="projectPath">
    /// The operator project file, or the directory that contains it, relative to the AppHost directory
    /// (e.g. <c>../MyOperator</c>).
    /// </param>
    /// <param name="configureManifests">Configures KubeOps Kubernetes manifest generation.</param>
    /// <returns>An <see cref="IResourceBuilder{DotnetProjectResource}"/> for further configuration.</returns>
    public static IResourceBuilder<DotnetProjectResource> AddKubeOps(
        this IDistributedApplicationBuilder builder,
        [ResourceName] string name,
        string projectPath,
        Action<KubeOpsKubernetesManifestOptions> configureManifests)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configureManifests);

        return builder.AddKubeOps(name, projectPath)
            .PublishAsKubernetesOperator(configureManifests);
    }

    /// <summary>
    /// Configures a KubeOps operator project as a Kubernetes operator in Aspire's publish output.
    /// </summary>
    /// <param name="builder">The operator project resource builder.</param>
    /// <param name="configure">Configures KubeOps Kubernetes manifest generation.</param>
    /// <returns>The same project builder so additional Aspire configuration can be chained.</returns>
    public static IResourceBuilder<DotnetProjectResource> PublishAsKubernetesOperator(
        this IResourceBuilder<DotnetProjectResource> builder,
        Action<KubeOpsKubernetesManifestOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var annotation = builder.Resource.Annotations.OfType<KubeOpsPublishAnnotation>().SingleOrDefault()
            ?? throw new InvalidOperationException(
                $"{nameof(PublishAsKubernetesOperator)} can only be used with project resources added via " +
                $"{nameof(AddKubeOps)}.");

        configure?.Invoke(annotation.Options);
        return builder;
    }

    /// <summary>
    /// Configures a KubeOps operator project as a Kubernetes operator for the selected compute environment.
    /// </summary>
    /// <param name="builder">The operator project resource builder.</param>
    /// <param name="target">The Kubernetes environment used for publish and deploy.</param>
    /// <param name="configure">Configures KubeOps Kubernetes manifest generation.</param>
    /// <returns>The same project builder after deployment target configuration is attached.</returns>
    public static IResourceBuilder<DotnetProjectResource> PublishAsKubernetesOperator(
        this IResourceBuilder<DotnetProjectResource> builder,
        IResourceBuilder<KubernetesEnvironmentResource> target,
        Action<KubeOpsKubernetesManifestOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(target);

        var annotation = builder.Resource.Annotations.OfType<KubeOpsPublishAnnotation>().SingleOrDefault()
            ?? throw new InvalidOperationException(
                $"{nameof(PublishAsKubernetesOperator)} can only be used with project resources added via " +
                $"{nameof(AddKubeOps)}.");

        builder.WithComputeEnvironment(target);
        ConfigureKubeOpsPublishing(builder, annotation.ProjectPath, annotation.Options);
        return builder.PublishAsKubernetesOperator(configure);
    }

    /// <summary>
    /// Configures a KubeOps operator project to run locally with a Kubernetes environment target.
    /// </summary>
    /// <param name="builder">The operator project resource builder.</param>
    /// <param name="target">The Kubernetes environment used by the local operator process.</param>
    /// <param name="configure">Configures local run behavior.</param>
    /// <returns>The same project builder after local run configuration is attached.</returns>
    public static IResourceBuilder<DotnetProjectResource> RunWithKubernetes(
        this IResourceBuilder<DotnetProjectResource> builder,
        IResourceBuilder<KubernetesEnvironmentResource> target,
        Action<KubeOpsRunOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(target);

        RemoveExplicitStart(builder.Resource);

        var publishAnnotation = builder.Resource.Annotations.OfType<KubeOpsPublishAnnotation>().SingleOrDefault()
            ?? throw new InvalidOperationException(
                $"{nameof(RunWithKubernetes)} can only be used with project resources added via " +
                $"{nameof(AddKubeOps)}.");

        var options = new KubeOpsRunOptions(target.Resource);
        configure?.Invoke(options);
        var runAnnotation = new KubeOpsRunAnnotation(options);
        builder.Resource.Annotations.Add(runAnnotation);
        ConfigureKubeOpsRun(builder, publishAnnotation, runAnnotation);
        return builder;
    }

    /// <summary>
    /// Configures a KubeOps operator project to run locally against a cluster resource that exposes its kubeconfig
    /// path as a connection string.
    /// </summary>
    /// <remarks>
    /// This overload targets cluster resources that are not <see cref="KubernetesEnvironmentResource"/>s but expose a
    /// kubeconfig path through <see cref="IResourceWithConnectionString"/> — for example a
    /// <c>K3sClusterResource</c> from the CommunityToolkit Aspire k3s integration, whose connection string is the
    /// host-accessible kubeconfig path. The operator process receives the cluster's <c>KUBECONFIG</c> (via
    /// <c>WithReference</c>), waits for the cluster to become ready (via <c>WaitFor</c>), starts automatically, and has
    /// its CRDs managed according to the configured <see cref="KubeOpsRunCrdMode"/>.
    /// </remarks>
    /// <typeparam name="TResource">The cluster resource type exposing a kubeconfig path as its connection string.</typeparam>
    /// <param name="builder">The operator project resource builder.</param>
    /// <param name="target">The cluster resource used by the local operator process.</param>
    /// <param name="configure">Configures local run behavior.</param>
    /// <returns>The same project builder after local run configuration is attached.</returns>
    public static IResourceBuilder<DotnetProjectResource> RunWithKubernetes<TResource>(
        this IResourceBuilder<DotnetProjectResource> builder,
        IResourceBuilder<TResource> target,
        Action<KubeOpsRunOptions>? configure = null)
        where TResource : class, IResource, IResourceWithConnectionString
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(target);

        RemoveExplicitStart(builder.Resource);

        var publishAnnotation = builder.Resource.Annotations.OfType<KubeOpsPublishAnnotation>().SingleOrDefault()
            ?? throw new InvalidOperationException(
                $"{nameof(RunWithKubernetes)} can only be used with project resources added via " +
                $"{nameof(AddKubeOps)}.");

        // Inject the cluster's KUBECONFIG into the operator process and defer start/CRD prep until it is ready.
        builder.WithReference(target);
        builder.WaitFor(target);

        var options = new KubeOpsRunOptions(
            target.Resource,
            cancellationToken => target.Resource.GetConnectionStringAsync(cancellationToken));
        configure?.Invoke(options);
        var runAnnotation = new KubeOpsRunAnnotation(options);
        builder.Resource.Annotations.Add(runAnnotation);
        ConfigureKubeOpsRun(builder, publishAnnotation, runAnnotation);
        return builder;
    }

    /// <summary>
    /// Exposes the operator's webhook endpoint through a Microsoft Dev Tunnel and passes the public tunnel URL to the
    /// operator, so a cluster that cannot reach the developer machine can still call the locally running webhooks.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The operator project must register its webhooks with <c>UseExternalWebhookEndpoint()</c> from
    /// <c>KubeOps.Operator.Web</c>, which reads the URL from <c>KubeOps__Webhooks__ExternalUrl</c>. The operator starts
    /// once the tunnel is running.
    /// </para>
    /// <para>
    /// The tunnel allows anonymous access because the Kubernetes API server cannot authenticate against the Dev Tunnels
    /// service. It requires the <c>devtunnel</c> CLI and a signed-in Microsoft or GitHub account. The tunnel ID is derived
    /// from the resource name and the AppHost, so the public URL stays the same across runs. Nothing is added in publish
    /// mode.
    /// </para>
    /// </remarks>
    /// <param name="builder">The operator project resource builder.</param>
    /// <param name="endpointName">The name of the operator's HTTP(S) endpoint that serves the webhooks.</param>
    /// <param name="configureTunnel">Optional additional configuration of the dev tunnel, e.g. its expiration.</param>
    /// <returns>The same project builder for chaining.</returns>
    public static IResourceBuilder<DotnetProjectResource> WithWebhookDevTunnel(
        this IResourceBuilder<DotnetProjectResource> builder,
        string endpointName = "http",
        Action<IResourceBuilder<DevTunnelResource>>? configureTunnel = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(endpointName);

        if (builder.ApplicationBuilder.ExecutionContext.IsPublishMode)
        {
            return builder;
        }

        var endpoint = builder.GetEndpoint(endpointName);
        var tunnel = builder.ApplicationBuilder
            .AddDevTunnel($"{builder.Resource.Name}-webhooks")
            .WithReference(endpoint, allowAnonymous: true);
        configureTunnel?.Invoke(tunnel);

        return builder
            .WithEnvironment(WebhookExternalUrlEnvironmentVariable, tunnel.GetEndpoint(endpoint))
            .WaitFor(tunnel);
    }

    internal static void RunKubeOpsGenerator(
        string projectPath,
        string outputPath,
        KubeOpsKubernetesManifestOptions options,
        string format)
    {
        var arguments = new List<string>(options.KubeOpsCliArguments)
        {
            "generate",
            "operator",
            "--format",
            format,
            "--out",
            outputPath,
            "--clear-out",
            "--no-ansi",
            "--namespace",
            GetNamespace(options),
            "--docker-image",
            options.DockerImage,
            "--docker-image-tag",
            options.DockerImageTag,
        };

        if (!string.IsNullOrWhiteSpace(options.RbacScope))
        {
            arguments.Add("--rbac-scope");
            arguments.Add(options.RbacScope);
        }

        if (!string.IsNullOrWhiteSpace(options.TargetFramework))
        {
            arguments.Add("--target-framework");
            arguments.Add(options.TargetFramework);
        }

        arguments.Add(GetOperatorName(options));
        arguments.Add(projectPath);

        var startInfo = new ProcessStartInfo
        {
            FileName = options.KubeOpsCliExecutable,
            WorkingDirectory = Path.GetDirectoryName(projectPath) ?? Environment.CurrentDirectory,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
        };

        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = StartProcess(
            startInfo,
            options.KubeOpsCliExecutable,
            $"Install the KubeOps CLI or configure {nameof(KubeOpsKubernetesManifestOptions)}." +
            $"{nameof(KubeOpsKubernetesManifestOptions.KubeOpsCliExecutable)}.");

        // Drain stderr concurrently: reading both streams one after the other blocks as soon as the CLI
        // fills the pipe buffer of the stream that is not being read.
        var stderrTask = process.StandardError.ReadToEndAsync();
        var stdout = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        var stderr = stderrTask.GetAwaiter().GetResult();

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"KubeOps CLI failed with exit code {process.ExitCode}.{Environment.NewLine}" +
                $"{stdout}{Environment.NewLine}{stderr}");
        }
    }

    /// <summary>
    /// The operator name passed to the KubeOps CLI.
    /// </summary>
    /// <param name="options">The manifest options.</param>
    /// <returns>The operator name.</returns>
    internal static string GetOperatorName(KubeOpsKubernetesManifestOptions options)
        => options.OperatorName ?? "operator";

    /// <summary>
    /// The namespace of the generated resources. Without <see cref="KubeOpsKubernetesManifestOptions.Namespace"/>,
    /// it is <c>&lt;operator name&gt;-system</c>, the namespace the KubeOps CLI generates the manifests for.
    /// </summary>
    /// <param name="options">The manifest options.</param>
    /// <returns>The namespace.</returns>
    internal static string GetNamespace(KubeOpsKubernetesManifestOptions options)
        => options.Namespace ?? $"{GetOperatorName(options)}-system";

    internal static void RewriteServiceAccountSubjects(JsonObject json, KubeOpsKubernetesManifestOptions options)
    {
        if (json["subjects"] is not JsonArray subjects)
        {
            return;
        }

        var namespaceName = GetNamespace(options);
        foreach (var subject in subjects.OfType<JsonObject>())
        {
            if (subject["kind"]?.GetValue<string>() is not "ServiceAccount")
            {
                continue;
            }

            subject["name"] = options.ServiceAccountName;
            subject["namespace"] = namespaceName;
        }
    }

    internal static BaseKubernetesResource CreateServiceAccount(KubeOpsKubernetesManifestOptions options)
        => new KubeOpsGeneratedKubernetesResource("v1", "ServiceAccount")
        {
            Metadata = new ObjectMetaV1
            {
                Name = options.ServiceAccountName,
                Namespace = GetNamespace(options),
            },
        };

    private static KubeOpsKubernetesManifestOptions CreateDefaultManifestOptions(string name)
        => new()
        {
            Namespace = $"{name}-system",
            OperatorName = name,
            ServiceAccountName = name,
        };

    private static void ConfigureKubeOpsPublishing(
        IResourceBuilder<DotnetProjectResource> project,
        string projectPath,
        KubeOpsKubernetesManifestOptions options)
        => project.PublishAsKubernetesService(kubernetes =>
        {
            ConfigureOperatorPod(kubernetes, project.Resource.Name, options);

            foreach (var resource in GenerateKubeOpsResources(projectPath, kubernetes, options))
            {
                kubernetes.AdditionalResources.Add(resource);
            }
        });

    private static void ConfigureStandaloneKubeOpsPublishing(
        IResourceBuilder<DotnetProjectResource> project,
        string projectPath,
        KubeOpsKubernetesManifestOptions options)
#pragma warning disable ASPIREPIPELINES001, ASPIREPIPELINES004
        => project.Resource.Annotations.Add(
            new PipelineStepAnnotation(context =>
            {
                var resource = context.Resource
                    ?? throw new InvalidOperationException("KubeOps publish step requires a resource context.");
                if (resource.GetComputeEnvironment() is KubernetesEnvironmentResource)
                {
                    return [];
                }

                return new[]
                {
                    new PipelineStep
                    {
                        Name = $"publish-{resource.Name}-kubeops",
                        Description = $"Generate KubeOps Kubernetes manifests for {resource.Name}.",
                        Resource = resource,
                        RequiredBySteps = [WellKnownPipelineSteps.Publish],
                        Action = async stepContext =>
                        {
                            var output = stepContext.Services
                                .GetRequiredService<IPipelineOutputService>()
                                .GetOutputDirectory(resource);

                            Directory.CreateDirectory(output);
                            RunKubeOpsGenerator(projectPath, output, options, "yaml");

                            await stepContext.ReportingStep.SucceedAsync(
                                $"Generated KubeOps Kubernetes manifests in '{output}'",
                                stepContext.CancellationToken);
                        },
                    },
                };
            }));
#pragma warning restore ASPIREPIPELINES001, ASPIREPIPELINES004

    private static void ConfigureKubeOpsRun(
        IResourceBuilder<DotnetProjectResource> project,
        KubeOpsPublishAnnotation publish,
        KubeOpsRunAnnotation run)
    {
        project.OnBeforeResourceStarted(
            async (_, _, cancellationToken) => await PrepareRunCrdsAsync(publish, run, cancellationToken));
        project.OnResourceStopped(
            async (_, _, cancellationToken) => await CleanupRunCrdsAsync(run, cancellationToken));
    }

    private static async Task PrepareRunCrdsAsync(
        KubeOpsPublishAnnotation publish,
        KubeOpsRunAnnotation run,
        CancellationToken cancellationToken)
    {
        if (run.Options.CrdMode is KubeOpsRunCrdMode.Skip)
        {
            return;
        }

        var kubeConfigPath = await run.Options.ResolveKubeConfigPathAsync(cancellationToken);

        foreach (var crd in GenerateKubeOpsJsonResources(publish.ProjectPath, publish.Options)
                     .Where(resource => IsKind(resource, "CustomResourceDefinition")))
        {
            var name = crd["metadata"]?["name"]?.GetValue<string>();
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            var exists = await KubernetesResourceExistsAsync(kubeConfigPath, "crd", name, cancellationToken);
            if (run.Options.CrdMode is KubeOpsRunCrdMode.RequireExisting)
            {
                if (!exists)
                {
                    throw new InvalidOperationException(
                        $"Kubernetes CRD '{name}' is required before running operator " +
                        $"'{GetOperatorName(publish.Options)}'.");
                }

                continue;
            }

            if (!exists || run.Options.CrdMode is KubeOpsRunCrdMode.Persistent)
            {
                await ApplyKubernetesJsonAsync(kubeConfigPath, crd, cancellationToken);
            }

            if (!exists && run.Options.CrdMode is KubeOpsRunCrdMode.Ephemeral)
            {
                run.CreatedCrds.Add(name);
            }
        }
    }

    private static async Task CleanupRunCrdsAsync(
        KubeOpsRunAnnotation run,
        CancellationToken cancellationToken)
    {
        if (run.Options.CrdMode is not KubeOpsRunCrdMode.Ephemeral)
        {
            return;
        }

        var kubeConfigPath = await run.Options.ResolveKubeConfigPathAsync(cancellationToken);

        foreach (var crd in run.CreatedCrds)
        {
            await RunKubectlAsync(
                kubeConfigPath,
                ["delete", "crd", crd, "--ignore-not-found"],
                cancellationToken,
                throwOnError: false);
        }
    }

    private static async Task<bool> KubernetesResourceExistsAsync(
        string? kubeConfigPath,
        string kind,
        string name,
        CancellationToken cancellationToken)
    {
        var exitCode = await RunKubectlAsync(
            kubeConfigPath,
            ["get", kind, name, "-o", "name"],
            cancellationToken,
            throwOnError: false);

        return exitCode == 0;
    }

    private static async Task ApplyKubernetesJsonAsync(
        string? kubeConfigPath,
        JsonObject resource,
        CancellationToken cancellationToken)
    {
        var file = Path.Combine(Path.GetTempPath(), "kubeops-aspire", $"{Guid.NewGuid():N}.json");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await File.WriteAllTextAsync(file, resource.ToJsonString(), cancellationToken);

        try
        {
            await RunKubectlAsync(kubeConfigPath, ["apply", "-f", file], cancellationToken);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [SuppressMessage(
        "Major Code Smell",
        "S4036:Searching OS commands in PATH is security-sensitive",
        Justification = "kubectl is intentionally resolved from PATH; its location is environment-specific and cannot be hardcoded.")]
    private static async Task<int> RunKubectlAsync(
        string? kubeConfigPath,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken,
        bool throwOnError = true)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "kubectl",
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
        };

        if (!string.IsNullOrWhiteSpace(kubeConfigPath))
        {
            startInfo.ArgumentList.Add("--kubeconfig");
            startInfo.ArgumentList.Add(kubeConfigPath);
        }

        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = StartProcess(
            startInfo,
            "kubectl",
            "Install kubectl or ensure it is available on PATH before using RunWithKubernetes.");
        var stdoutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);

        if (throwOnError && process.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"kubectl failed with exit code {process.ExitCode}.{Environment.NewLine}" +
                $"{await stdoutTask}{Environment.NewLine}{await stderrTask}");
        }

        return process.ExitCode;
    }

    private static void ConfigureOperatorPod(
        KubernetesResource kubernetes,
        string name,
        KubeOpsKubernetesManifestOptions options)
    {
        var podSpec = kubernetes.Workload?.PodTemplate.Spec;
        if (podSpec is null)
        {
            return;
        }

        podSpec.ServiceAccountName = options.ServiceAccountName;

        var container = podSpec.Containers.FirstOrDefault(container => container.Name == name)
            ?? podSpec.Containers.FirstOrDefault();
        if (container is null || container.Env.Any(env => env.Name == "POD_NAMESPACE"))
        {
            return;
        }

        container.Env.Add(
            new EnvVarV1
            {
                Name = "POD_NAMESPACE",
                ValueFrom = new EnvVarSourceV1
                {
                    FieldRef = new ObjectFieldSelectorV1 { FieldPath = "metadata.namespace" },
                },
            });
    }

    private static void RemoveExplicitStart(IResource resource)
    {
        var explicitStartAnnotations = resource.Annotations
            .OfType<ExplicitStartupAnnotation>()
            .Cast<IResourceAnnotation>()
            .ToList();

        foreach (var annotation in explicitStartAnnotations)
        {
            resource.Annotations.Remove(annotation);
        }
    }

    private static IEnumerable<BaseKubernetesResource> GenerateKubeOpsResources(
        string projectPath,
        KubernetesResource kubernetes,
        KubeOpsKubernetesManifestOptions options)
    {
        foreach (var json in GenerateKubeOpsJsonResources(projectPath, options))
        {
            if (IsKind(json, "Deployment"))
            {
                MergeKubeOpsDeployment(kubernetes, json);
                continue;
            }

            if (!TryCreateKubernetesResource(json, options, out var resource))
            {
                continue;
            }

            yield return resource;
        }

        if (options.IncludeServiceAccount)
        {
            yield return CreateServiceAccount(options);
        }
    }

    private static IEnumerable<JsonObject> GenerateKubeOpsJsonResources(
        string projectPath,
        KubeOpsKubernetesManifestOptions options)
    {
        var outputPath = Path.Combine(
            Path.GetTempPath(),
            "kubeops-aspire",
            Guid.NewGuid().ToString("N"));

        try
        {
            Directory.CreateDirectory(outputPath);
            RunKubeOpsGenerator(projectPath, outputPath, options, "json");

            foreach (var file in Directory.EnumerateFiles(outputPath, "*.json"))
            {
                var json = JsonNode.Parse(File.ReadAllText(file))?.AsObject();
                if (json is null)
                {
                    continue;
                }

                yield return json;
            }
        }
        finally
        {
            try
            {
                Directory.Delete(outputPath, true);
            }
            catch (DirectoryNotFoundException)
            {
                // The generator did not create an output directory.
            }
        }
    }

    private static Process StartProcess(ProcessStartInfo startInfo, string executable, string failureHint)
    {
        try
        {
            return Process.Start(startInfo)
                ?? throw new InvalidOperationException($"Failed to start '{executable}'.");
        }
        catch (Win32Exception exception)
        {
            throw new InvalidOperationException(
                $"Failed to start '{executable}'. {failureHint}",
                exception);
        }
    }

    private static bool TryCreateKubernetesResource(
        JsonObject json,
        KubeOpsKubernetesManifestOptions options,
        out BaseKubernetesResource resource)
    {
        resource = null!;

        var apiVersion = json["apiVersion"]?.GetValue<string>();
        var kind = json["kind"]?.GetValue<string>();
        if (string.IsNullOrWhiteSpace(apiVersion) || string.IsNullOrWhiteSpace(kind) || ShouldSkip(kind, options))
        {
            return false;
        }

        RewriteServiceAccountSubjects(json, options);

        var generated = new KubeOpsGeneratedKubernetesResource(apiVersion, kind)
        {
            Metadata = CreateMetadata(json["metadata"] as JsonObject),
            Data = ConvertJson(json["data"]),
            StringData = ConvertJson(json["stringData"]),
            Type = ConvertJson(json["type"]),
            Spec = ConvertJson(json["spec"]),
            Rules = ConvertJson(json["rules"]),
            RoleRef = ConvertJson(json["roleRef"]),
            Subjects = ConvertJson(json["subjects"]),
            Webhooks = ConvertJson(json["webhooks"]),
            Secrets = ConvertJson(json["secrets"]),
            ImagePullSecrets = ConvertJson(json["imagePullSecrets"]),
        };

        resource = generated;
        return true;
    }

    private static bool ShouldSkip(string kind, KubeOpsKubernetesManifestOptions options)
        => kind is "Namespace" or "Kustomization"
           || (!options.IncludeCrds && kind is "CustomResourceDefinition")
           || (!options.IncludeRbac && kind is "ClusterRole" or "ClusterRoleBinding" or "Role" or "RoleBinding");

    private static bool IsKind(JsonObject json, string kind)
        => string.Equals(json["kind"]?.GetValue<string>(), kind, StringComparison.Ordinal);

    private static void MergeKubeOpsDeployment(KubernetesResource kubernetes, JsonObject deployment)
    {
        var generatedSpec = deployment["spec"] as JsonObject;
        if (generatedSpec is null)
        {
            return;
        }

        if (kubernetes.Workload is Deployment workload)
        {
            if (TryGetInt32(generatedSpec["replicas"], out var replicas))
            {
                workload.Spec.Replicas = replicas;
            }

            if (TryGetInt32(generatedSpec["revisionHistoryLimit"], out var revisionHistoryLimit))
            {
                workload.Spec.RevisionHistoryLimit = revisionHistoryLimit;
            }
        }

        var generatedPodSpec = generatedSpec["template"]?["spec"] as JsonObject;
        var podSpec = kubernetes.Workload?.PodTemplate.Spec;
        if (generatedPodSpec is null || podSpec is null)
        {
            return;
        }

        if (TryGetInt64(generatedPodSpec["terminationGracePeriodSeconds"], out var terminationGracePeriodSeconds))
        {
            podSpec.TerminationGracePeriodSeconds = terminationGracePeriodSeconds;
        }

        var generatedContainer = (generatedPodSpec["containers"] as JsonArray)?
            .OfType<JsonObject>()
            .FirstOrDefault();
        var container = podSpec.Containers.FirstOrDefault();
        if (generatedContainer is null || container is null)
        {
            return;
        }

        MergeEnvironmentVariables(container, generatedContainer["env"] as JsonArray);
        MergeResourceRequirements(container, generatedContainer["resources"] as JsonObject);
    }

    private static void MergeEnvironmentVariables(ContainerV1 container, JsonArray? generatedEnvironment)
    {
        if (generatedEnvironment is null)
        {
            return;
        }

        foreach (var generatedVariable in generatedEnvironment.OfType<JsonObject>())
        {
            var name = generatedVariable["name"]?.GetValue<string>();
            if (string.IsNullOrWhiteSpace(name) || container.Env.Any(env => env.Name == name))
            {
                continue;
            }

            var environmentVariable = new EnvVarV1 { Name = name };
            if (generatedVariable["value"]?.GetValue<string>() is { } value)
            {
                environmentVariable.Value = value;
            }
            else if (generatedVariable["valueFrom"]?["fieldRef"] is JsonObject fieldRef
                     && fieldRef["fieldPath"]?.GetValue<string>() is { } fieldPath)
            {
                environmentVariable.ValueFrom = new EnvVarSourceV1
                {
                    FieldRef = new ObjectFieldSelectorV1
                    {
                        FieldPath = fieldPath,
                    },
                };
            }

            container.Env.Add(environmentVariable);
        }
    }

    private static void MergeResourceRequirements(ContainerV1 container, JsonObject? generatedResources)
    {
        if (generatedResources is null)
        {
            return;
        }

        container.Resources ??= new ResourceRequirementsV1();
        CopyStringDictionary(
            generatedResources["limits"] as JsonObject,
            container.Resources.Limits);
        CopyStringDictionary(
            generatedResources["requests"] as JsonObject,
            container.Resources.Requests);
    }

    private static void CopyStringDictionary(JsonObject? source, IDictionary<string, string> target)
    {
        if (source is null)
        {
            return;
        }

        foreach (var item in ConvertStringDictionary(source) ?? [])
        {
            target[item.Key] = item.Value;
        }
    }

    private static bool TryGetInt32(JsonNode? node, out int value)
    {
        if (node is JsonValue jsonValue && jsonValue.TryGetValue(out value))
        {
            return true;
        }

        value = 0;
        return false;
    }

    private static bool TryGetInt64(JsonNode? node, out long value)
    {
        if (node is JsonValue jsonValue && jsonValue.TryGetValue(out value))
        {
            return true;
        }

        value = 0;
        return false;
    }

    private static ObjectMetaV1 CreateMetadata(JsonObject? metadata)
    {
        var result = new ObjectMetaV1();
        if (metadata?["name"]?.GetValue<string>() is { } name)
        {
            result.Name = name;
        }

        if (metadata?["namespace"]?.GetValue<string>() is { } namespaceName)
        {
            result.Namespace = namespaceName;
        }

        if (ConvertStringDictionary(metadata?["labels"] as JsonObject) is { } labels)
        {
            result.Labels = labels;
        }

        if (ConvertStringDictionary(metadata?["annotations"] as JsonObject) is { } annotations)
        {
            foreach (var annotation in annotations)
            {
                result.Annotations[annotation.Key] = annotation.Value;
            }
        }

        return result;
    }

    private static Dictionary<string, string>? ConvertStringDictionary(JsonObject? json)
        => json?.ToDictionary(
            property => property.Key,
            property => property.Value?.GetValue<string>() ?? string.Empty);

    private static object? ConvertJson(JsonNode? node)
        => node switch
        {
            null => null,
            JsonObject jsonObject => jsonObject.ToDictionary(
                property => property.Key,
                property => ConvertJson(property.Value)),
            JsonArray jsonArray => jsonArray.Select(ConvertJson).ToList(),
            JsonValue jsonValue when jsonValue.TryGetValue<string>(out var value) => value,
            JsonValue jsonValue when jsonValue.TryGetValue<bool>(out var value) => value,
            JsonValue jsonValue when jsonValue.TryGetValue<long>(out var value) => value,
            JsonValue jsonValue when jsonValue.TryGetValue<double>(out var value) => value,
            _ => node.ToJsonString(),
        };
}
