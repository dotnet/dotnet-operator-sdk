// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information.

using FluentAssertions;

using k8s;
using k8s.Models;

using KubeOps.Operator.Logging;

namespace KubeOps.Operator.Test.Logging;

[Trait(TestTrait.Category, TestCategory.UnitTest)]
[Trait(TestTrait.Area, TestArea.Logging)]
public sealed class EntityLoggingScopeTest
{
    [Fact]
    public void CreateFor_Takes_The_Kind_From_The_Type_When_The_Entity_Has_None()
    {
        // A built-in type created with new carries no kind (#989).
        var secret = new V1Secret { Metadata = new() { Name = "my-secret", NamespaceProperty = "default" } };

        var items = EntityLoggingScope.CreateFor(WatchEventType.Modified, secret).ToDictionary();

        items["Kind"].Should().Be(V1Secret.KubeKind);
    }
}
