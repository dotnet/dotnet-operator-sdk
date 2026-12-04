// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information.

using FluentAssertions;

using k8s.Models;

using KubeOps.Abstractions.Entities;

namespace KubeOps.Abstractions.Test.Entities;

[Trait(TestTrait.Category, TestCategory.UnitTest)]
[Trait(TestTrait.Area, TestArea.Entities)]
public sealed class KubernetesExtensionsTypeMetaTest
{
    [Fact]
    public void GetKind_And_GetApiVersion_Return_The_Values_Of_The_Object()
    {
        var secret = new V1Secret { ApiVersion = "v1beta1", Kind = "OtherKind", Metadata = new() };

        secret.GetKind().Should().Be("OtherKind");
        secret.GetApiVersion().Should().Be("v1beta1");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void GetKind_And_GetApiVersion_Fall_Back_To_The_Type_Of_A_Built_In_Type(string? value)
    {
        var secret = new V1Secret { ApiVersion = value, Kind = value, Metadata = new() { Name = "my-secret" } };

        secret.GetKind().Should().Be("Secret");
        secret.GetApiVersion().Should().Be("v1");
    }

    [Fact]
    public void GetApiVersion_Falls_Back_To_Group_And_Version_Of_The_Type()
    {
        var deployment = new V1Deployment { Metadata = new() { Name = "my-deployment" } };

        deployment.GetKind().Should().Be("Deployment");
        deployment.GetApiVersion().Should().Be("apps/v1");
    }
}
