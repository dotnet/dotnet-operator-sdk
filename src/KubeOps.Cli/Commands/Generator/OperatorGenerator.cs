// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information.

using System.CommandLine;
using System.Text;

using k8s;
using k8s.Models;

using KubeOps.Abstractions.Kustomize;
using KubeOps.Abstractions.Rbac;
using KubeOps.Cli.Extensions;
using KubeOps.Cli.Generators;
using KubeOps.Cli.Output;
using KubeOps.Cli.Transpilation;
using KubeOps.Transpiler;

using Spectre.Console;

namespace KubeOps.Cli.Commands.Generator;

internal static class OperatorGenerator
{
    private const string CommandName = "operator";
    private const string OperatorName = "operator";

    public static Command Command
    {
        get
        {
            var cmd =
                new Command(
                    CommandName,
                    "Generates all required resources and configs for the operator to be built and run.")
                {
                    Options.ClearOutputPath,
                    Options.OutputFormat,
                    Options.OutputPath,
                    Options.SolutionProjectRegex,
                    Options.TargetFramework,
                    Options.AccessibleDockerImage,
                    Options.AccessibleDockerTag,
                    Options.NoAnsi,
                    Options.OperatorNamespace,
                    Options.RbacScope,
                    Arguments.OperatorName,
                    Arguments.SolutionOrProjectFile,
                };
            cmd.Aliases.Add("op");
            cmd.SetAction(result => Handler(AnsiConsole.Console, result));

            return cmd;
        }
    }

    internal static async Task<int> Handler(IAnsiConsole console, ParseResult parseResult)
    {
        console.ApplyOptions(parseResult);

        var name = parseResult.GetValue(Arguments.OperatorName) ?? OperatorName;
        var file = parseResult.GetValue(Arguments.SolutionOrProjectFile);
        var outPath = parseResult.GetValue(Options.OutputPath);
        var format = parseResult.GetValue(Options.OutputFormat);
        var dockerImage = parseResult.GetValue(Options.AccessibleDockerImage)!;
        var dockerImageTag = parseResult.GetValue(Options.AccessibleDockerTag)!;
        var operatorNamespace = parseResult.GetValue(Options.OperatorNamespace);
        var rbacScope = parseResult.GetValue(Options.RbacScope);
        var result = new ResultOutput(console, format);
        console.WriteLine("Generate operator resources.");

        console.MarkupLine("[green]Load Project/Solution file.[/]");
        var parser = await AssemblyLoader.ForProjectOrSolution(console, file, parseResult);

        var rbacTarget = OperatorRbacTargetResolver.Resolve(
            rbacScope,
            parser.GetOperatorWatchScope(),
            operatorNamespace,
            name);
        var watchScope = rbacTarget.Scope;
        var effectiveNamespace = rbacTarget.Namespace;

        var diagnostics = rbacTarget.ReportDiagnostics
            ? parser.GetOperatorWatchScope().Diagnostics ?? []
            : [];
        foreach (var diagnostic in diagnostics)
        {
            console.MarkupLineInterpolated($"[yellow]Warning:[/] {diagnostic}");
        }

        if (diagnostics.Count > 0)
        {
            console.MarkupLine(
                "[yellow]Warning:[/] Falling back to cluster wide RBAC. Use '--rbac-scope namespaced' to " +
                "generate a Role and RoleBinding explicitly.");
        }

        if (watchScope.Kind == OperatorWatchScopeKind.Namespaced
            && parser.GetRbacAttributes().Any(attribute =>
                attribute.AttributeType == parser.GetContextType<GenericRbacAttribute>()))
        {
            console.MarkupLine(
                "[yellow]Warning:[/] Generic RBAC rules must reference namespaced resources when the operator " +
                "watch namespace is configured.");
        }

        var mutators = parser.GetMutatedEntities().ToList();
        var validators = parser.GetValidatedEntities().ToList();
        var hasConversionWebhooks = parser.GetConvertedEntities().Any();
        var hasWebhooks = mutators.Count > 0 || validators.Count > 0 || hasConversionWebhooks;

        console.MarkupLine("[green]Generate RBAC rules.[/]");
        new RbacGenerator(parser, format, effectiveNamespace, watchScope).Generate(result);

        console.MarkupLine("[green]Generate Dockerfile.[/]");
        new DockerfileGenerator(hasWebhooks).Generate(result);

        byte[] caBundle = [];
        if (hasWebhooks)
        {
            console.MarkupLine(
                "[yellow]The operator contains webhooks of some sort, generating webhook operator specific resources.[/]");

            console.MarkupLine("[green]Generate CA and Server certificates.[/]");
            new CertificateGenerator($"{name}-{OperatorName}", effectiveNamespace).Generate(result);

            console.MarkupLine("[green]Generate Deployment and Service.[/]");
            new WebhookDeploymentGenerator(format).Generate(result);

            caBundle = Encoding.ASCII.GetBytes(result["ca.pem"].ToString() ?? string.Empty);

            console.MarkupLine("[green]Generate Validation Webhooks.[/]");
            new ValidationWebhookGenerator(validators, caBundle, format).Generate(result);

            console.MarkupLine("[green]Generate Mutation Webhooks.[/]");
            new MutationWebhookGenerator(mutators, caBundle, format).Generate(result);
        }
        else
        {
            console.MarkupLine("[green]Generate Deployment.[/]");
            new DeploymentGenerator(format).Generate(result);
        }

        console.MarkupLine("[green]Generate CRDs.[/]");
        new CrdGenerator(parser, caBundle, effectiveNamespace, format).Generate(result);

        if (rbacTarget.GenerateNamespace)
        {
            result.Add(
                $"namespace.{format.GetFileExtension()}",
                new V1Namespace { Metadata = new() { Name = "system" } }.Initialize());
        }

        // Kustomize only finds its config under a YAML file name, regardless of the format of the resources.
        result.Add(
            "kustomization.yaml",
            new KustomizationConfig
            {
                NamePrefix = $"{name}-",
                Namespace = effectiveNamespace,
                Labels = [new(new Dictionary<string, string> { { OperatorName, name }, })],
                Resources = result.DefaultFormatFiles.ToList(),
                Configurations = hasConversionWebhooks ? [KustomizeConfigGenerator.FileName] : null,
                Images =
                    new List<KustomizationImage>
                    {
                        new() { Name = OperatorName, NewName = dockerImage, NewTag = dockerImageTag, },
                    },
                ConfigMapGenerator = hasWebhooks
                    ? new List<KustomizationConfigMapGenerator>
                    {
                        new()
                        {
                            Name = "webhook-config",
                            Literals = new List<string>
                            {
                                "KESTREL__ENDPOINTS__HTTP__URL=http://0.0.0.0:5000",
                                "KESTREL__ENDPOINTS__HTTPS__URL=https://0.0.0.0:5001",
                                "KESTREL__ENDPOINTS__HTTPS__CERTIFICATE__PATH=/certs/svc.pem",
                                "KESTREL__ENDPOINTS__HTTPS__CERTIFICATE__KEYPATH=/certs/svc-key.pem",
                            },
                        },
                    }
                    : null,
                SecretGenerator = hasWebhooks
                    ? new List<KustomizationSecretGenerator>
                    {
                        new() { Name = "webhook-ca", Files = new List<string> { "ca.pem", "ca-key.pem", }, },
                        new() { Name = "webhook-cert", Files = new List<string> { "svc.pem", "svc-key.pem", }, },
                    }
                    : null,
            },
            OutputFormat.Yaml);

        // A configuration of kustomize, not one of its resources: added after the kustomization, so that it is not
        // listed in its resources even with the plain output format.
        if (hasConversionWebhooks)
        {
            new KustomizeConfigGenerator().Generate(result);
        }

        if (outPath is not null)
        {
            if (parseResult.GetValue(Options.ClearOutputPath))
            {
                console.MarkupLine("[yellow]Clear output path.[/]");
                try
                {
                    Directory.Delete(outPath, true);
                }
                catch (DirectoryNotFoundException)
                {
                    // the dir is not present, so we don't need to delete it.
                }
                catch (Exception e)
                {
                    console.MarkupLineInterpolated($"[red]Could not clear output path: {e.Message}[/]");
                }
            }

            console.MarkupLineInterpolated($"[green]Write output to {outPath}.[/]");
            await result.Write(outPath);
        }
        else
        {
            result.Write();
        }

        return ExitCodes.Success;
    }
}
