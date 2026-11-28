// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information.

using System.Text.Json.Serialization;

namespace KubeOps.Operator.Web.Webhooks.Conversion;

/// <summary>
/// Base class for conversion review requests.
/// </summary>
public abstract class ConversionReview
{
    [JsonPropertyName("apiVersion")]
    public string ApiVersion => "apiextensions.k8s.io/v1";

    [JsonPropertyName("kind")]
    public string Kind => "ConversionReview";
}
