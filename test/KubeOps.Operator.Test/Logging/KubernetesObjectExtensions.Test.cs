// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information.

using FluentAssertions;

using k8s.Models;

using KubeOps.Operator.Logging;

namespace KubeOps.Operator.Test.Logging;

[Trait(TestTrait.Category, TestCategory.UnitTest)]
[Trait(TestTrait.Area, TestArea.Logging)]
public sealed class KubernetesObjectExtensionsTest
{
    [Fact]
    public void ToIdentifierString_Should_Include_Kind_Name_And_Uid_When_All_Present()
    {
        var obj = CreateObject(name: "my-config", uid: "abc-123");

        obj.ToIdentifierString().Should().Be($"{V1ConfigMap.KubeKind}/my-config (UID: abc-123)");
    }

    [Fact]
    public void ToIdentifierString_Should_Omit_Name_When_Name_Is_Absent()
    {
        var obj = CreateObject(name: null, uid: "abc-123");

        obj.ToIdentifierString().Should().Be($"{V1ConfigMap.KubeKind} (UID: abc-123)");
    }

    [Fact]
    public void ToIdentifierString_Should_Omit_Uid_When_Uid_Is_Absent()
    {
        var obj = CreateObject(name: "my-config", uid: null);

        obj.ToIdentifierString().Should().Be($"{V1ConfigMap.KubeKind}/my-config");
    }

    [Fact]
    public void ToIdentifierString_Should_Return_Only_Kind_When_Name_And_Uid_Are_Absent()
    {
        var obj = CreateObject(name: null, uid: null);

        obj.ToIdentifierString().Should().Be($"{V1ConfigMap.KubeKind}");
    }

    [Fact]
    public void ToIdentifierString_Should_Take_The_Kind_From_The_Type_When_The_Object_Has_None()
    {
        // A built-in type created with new carries no kind (#989).
        var secret = new V1Secret { Metadata = new() { Name = "my-secret" } };

        secret.ToIdentifierString().Should().Be($"{V1Secret.KubeKind}/my-secret");
    }

    [Fact]
    public void ObjectReference_ToIdentifierString_Should_Include_Kind_Name_And_Uid_When_All_Present()
    {
        var obj = CreateObjectReference(name: "my-config", uid: "abc-123");

        obj.ToIdentifierString().Should().Be($"{V1ConfigMap.KubeKind}/my-config (UID: abc-123)");
    }

    [Fact]
    public void ObjectReference_ToIdentifierString_Should_Omit_Name_When_Name_Is_Absent()
    {
        var obj = CreateObjectReference(name: null, uid: "abc-123");

        obj.ToIdentifierString().Should().Be($"{V1ConfigMap.KubeKind} (UID: abc-123)");
    }

    [Fact]
    public void ObjectReference_ToIdentifierString_Should_Omit_Uid_When_Uid_Is_Absent()
    {
        var obj = CreateObjectReference(name: "my-config", uid: null);

        obj.ToIdentifierString().Should().Be($"{V1ConfigMap.KubeKind}/my-config");
    }

    [Fact]
    public void ObjectReference_ToIdentifierString_Should_Return_Only_Kind_When_Name_And_Uid_Are_Absent()
    {
        var obj = CreateObjectReference(name: null, uid: null);

        obj.ToIdentifierString().Should().Be($"{V1ConfigMap.KubeKind}");
    }

    [Fact]
    public void OwnerReference_ToIdentifierString_Should_Include_Kind_Name_And_Uid_When_All_Present()
    {
        var obj = CreateOwnerReference(name: "my-config", uid: "abc-123");

        obj.ToIdentifierString().Should().Be($"{V1ConfigMap.KubeKind}/my-config (UID: abc-123)");
    }

    [Fact]
    public void OwnerReference_ToIdentifierString_Should_Omit_Name_When_Name_Is_Absent()
    {
        var obj = CreateOwnerReference(name: null, uid: "abc-123");

        obj.ToIdentifierString().Should().Be($"{V1ConfigMap.KubeKind} (UID: abc-123)");
    }

    [Fact]
    public void OwnerReference_ToIdentifierString_Should_Omit_Uid_When_Uid_Is_Absent()
    {
        var obj = CreateOwnerReference(name: "my-config", uid: null);

        obj.ToIdentifierString().Should().Be($"{V1ConfigMap.KubeKind}/my-config");
    }

    [Fact]
    public void OwnerReference_ToIdentifierString_Should_Return_Only_Kind_When_Name_And_Uid_Are_Absent()
    {
        var obj = CreateOwnerReference(name: null, uid: null);

        obj.ToIdentifierString().Should().Be($"{V1ConfigMap.KubeKind}");
    }

    private static V1ConfigMap CreateObject(string? name, string? uid)
        => new()
        {
            Kind = V1ConfigMap.KubeKind,
            Metadata = new()
            {
                Name = name,
                Uid = uid,
            },
        };

    private static V1ObjectReference CreateObjectReference(string? name, string? uid)
        => new()
        {
            Kind = V1ConfigMap.KubeKind,
            Name = name,
            Uid = uid,
        };

    private static V1OwnerReference CreateOwnerReference(string? name, string? uid)
        => new()
        {
            Kind = V1ConfigMap.KubeKind,
            Name = name,
            Uid = uid,
        };
}
