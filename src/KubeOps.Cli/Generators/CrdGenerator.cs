// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information.

using System.Reflection;

using k8s.Models;

using KubeOps.Cli.Output;
using KubeOps.Cli.Transpilation;
using KubeOps.Transpiler;

namespace KubeOps.Cli.Generators;

internal sealed class CrdGenerator(
    MetadataLoadContext parser,
    byte[] caBundle,
    string @namespace,
    OutputFormat outputFormat)
    : IConfigGenerator
{
    public void Generate(ResultOutput output)
    {
        var crds = parser.Transpile(parser.GetEntities(), parser.GetInheritedAttributeResolver()).ToList();
        var conversionWebhooks = parser.GetConvertedEntities().ToList();

        foreach (var crd in crds)
        {
            var conversionWebhook = conversionWebhooks
                .Find(wh => crd.Spec.Group == wh.Metadata.Group && crd.Spec.Names.Kind == wh.Metadata.Kind);

            ConfigureConversion(crd, conversionWebhook?.WebhookPath, caBundle, @namespace);

            output.Add($"{crd.Metadata.Name.Replace('.', '_')}.{outputFormat.GetFileExtension()}", crd);
        }
    }

    // Points the conversion webhook at the service of the operator. The API server requires the namespace of the
    // service; kustomize replaces it with the namespace of the kustomization and, through the configuration of the
    // KustomizeConfigGenerator, the name with the prefixed service name. Without a webhook path, no conversion
    // webhook is registered for the CRD.
    internal static void ConfigureConversion(
        V1CustomResourceDefinition crd,
        string? webhookPath,
        byte[] caBundle,
        string @namespace)
    {
        crd.Spec.Conversion = webhookPath is not null
            ? new()
            {
                Strategy = "Webhook",
                Webhook = new()
                {
                    ConversionReviewVersions = ["v1"],
                    ClientConfig = new()
                    {
                        CaBundle = caBundle,
                        Service = new()
                        {
                            Path = webhookPath,
                            Name = WebhookDeploymentGenerator.ServiceName,
                            NamespaceProperty = @namespace,
                        },
                    },
                },
            }
            : new() { Strategy = "None" };
    }
}
