// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information.

using System.Diagnostics.CodeAnalysis;

using k8s;
using k8s.Models;

namespace KubeOps.Operator.Finalizer;

/// <summary>
/// The identifier a finalizer for <typeparamref name="TEntity"/> was registered with. The reconciler attaches these
/// identifiers to entities, so they match the keys the finalizers are resolved with on deletion.
/// </summary>
/// <typeparam name="TEntity">The entity type the finalizer belongs to.</typeparam>
/// <param name="Identifier">The finalizer identifier, as passed to <c>AddFinalizer</c>.</param>
[SuppressMessage(
    "Major Code Smell",
    "S2326:Unused type parameters should be removed",
    Justification = "TEntity is a phantom type that keeps the registrations of each entity type apart.")]
internal sealed record EntityFinalizerRegistration<TEntity>(string Identifier)
    where TEntity : IKubernetesObject<V1ObjectMeta>;
