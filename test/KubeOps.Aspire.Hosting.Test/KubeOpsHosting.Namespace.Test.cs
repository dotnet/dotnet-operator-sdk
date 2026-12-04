// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information.

using System.Text.Json.Nodes;

using Aspire.Hosting;

using FluentAssertions;

namespace KubeOps.Aspire.Hosting.Test;

[Trait(TestTrait.Category, TestCategory.UnitTest)]
[Trait(TestTrait.Area, TestArea.Aspire)]
public sealed class KubeOpsHostingNamespaceTest
{
    [Theory]
    [InlineData("custom", "my-operator", "custom")]
    [InlineData(null, "my-operator", "my-operator-system")]
    [InlineData(null, null, "operator-system")]
    public void GetNamespace_Falls_Back_To_The_Operator_System_Namespace(
        string? @namespace,
        string? operatorName,
        string expected)
        => KubeOpsHostingExtensions.GetNamespace(Options(@namespace, operatorName)).Should().Be(expected);

    [Fact]
    public void CreateServiceAccount_Uses_The_Default_Namespace_Without_Namespace()
    {
        var serviceAccount = KubeOpsHostingExtensions.CreateServiceAccount(Options(null, "my-operator"));

        serviceAccount.Metadata.Name.Should().Be("my-operator");
        serviceAccount.Metadata.Namespace.Should().Be("my-operator-system");
    }

    [Fact]
    public void RewriteServiceAccountSubjects_Uses_The_Default_Namespace_Without_Namespace()
    {
        var binding = new JsonObject
        {
            ["kind"] = "ClusterRoleBinding",
            ["subjects"] = new JsonArray(new JsonObject
            {
                ["kind"] = "ServiceAccount",
                ["name"] = "default",
                ["namespace"] = "default",
            }),
        };

        KubeOpsHostingExtensions.RewriteServiceAccountSubjects(binding, Options(null, "my-operator"));

        var subject = binding["subjects"]!.AsArray().Single()!.AsObject();
        subject["name"]!.GetValue<string>().Should().Be("my-operator");
        subject["namespace"]!.GetValue<string>().Should().Be("my-operator-system");
    }

    private static KubeOpsKubernetesManifestOptions Options(string? @namespace, string? operatorName)
        => new()
        {
            Namespace = @namespace,
            OperatorName = operatorName,
            ServiceAccountName = operatorName ?? "default",
        };
}
