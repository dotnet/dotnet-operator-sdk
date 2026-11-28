// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information.

using System.Runtime.Versioning;

using KubeOps.Operator.Web.Webhooks.Conversion;

namespace KubeOps.Cli.Test.Operator;

[RequiresPreviewFeatures]
[ConversionWebhook(typeof(V2CliTestEntity))]
public sealed class V2CliTestEntityConversionWebhook : ConversionWebhook<V2CliTestEntity>
{
    protected override IEnumerable<IEntityConverter<V2CliTestEntity>> Converters => [new V1ToV2()];

    private sealed class V1ToV2 : IEntityConverter<V1CliTestEntity, V2CliTestEntity>
    {
        // The entities are not partial, so no generated constructor sets apiVersion and kind.
        public V2CliTestEntity Convert(V1CliTestEntity from) => new()
        {
            ApiVersion = "clitest.kubeops.dev/v2",
            Kind = "CliTestEntity",
            Metadata = from.Metadata,
            Spec = new() { User = from.Spec.Username },
        };

        public V1CliTestEntity Revert(V2CliTestEntity to) => new()
        {
            ApiVersion = "clitest.kubeops.dev/v1",
            Kind = "CliTestEntity",
            Metadata = to.Metadata,
            Spec = new() { Username = to.Spec.User },
        };
    }
}
