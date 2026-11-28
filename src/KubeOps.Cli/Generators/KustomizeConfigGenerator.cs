// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information.

using KubeOps.Cli.Output;

namespace KubeOps.Cli.Generators;

/// <summary>
/// Generates the kustomize configuration that lets kustomize rename the service in the conversion webhook of a CRD.
/// Kustomize renames this reference for validation and mutation webhooks on its own, but not for CRDs; without
/// it, the CRD would point at <see cref="WebhookDeploymentGenerator.ServiceName"/> instead of the prefixed service.
/// </summary>
internal sealed class KustomizeConfigGenerator : IConfigGenerator
{
    public const string FileName = "kustomizeconfig.yaml";

    public void Generate(ResultOutput output)
        => output.Add(
            FileName,
            """
            nameReference:
            - kind: Service
              version: v1
              fieldSpecs:
              - kind: CustomResourceDefinition
                version: v1
                group: apiextensions.k8s.io
                path: spec/conversion/webhook/clientConfig/service/name

            """.ReplaceLineEndings("\n"),
            OutputFormat.Plain);
}
