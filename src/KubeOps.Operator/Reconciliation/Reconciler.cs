// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information.

using k8s;
using k8s.Models;

using KubeOps.Abstractions.Builder;
using KubeOps.Abstractions.Reconciliation;
using KubeOps.Abstractions.Reconciliation.Controller;
using KubeOps.Abstractions.Reconciliation.Finalizer;
using KubeOps.KubernetesClient;
using KubeOps.Operator.Finalizer;
using KubeOps.Operator.Logging;
using KubeOps.Operator.Metrics;
using KubeOps.Operator.Queue;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace KubeOps.Operator.Reconciliation;

/// <summary>
/// The Reconciler class provides mechanisms for handling creation, modification, and deletion
/// events for Kubernetes objects of the specified entity type. It implements the IReconciler
/// interface and facilitates the reconciliation of desired and actual states of the entity.
/// </summary>
/// <typeparam name="TEntity">
/// The type of the Kubernetes entity being reconciled. Must implement IKubernetesObject
/// with V1ObjectMeta.
/// </typeparam>
/// <remarks>
/// This class leverages logging, caching, and client services to manage and process
/// Kubernetes objects effectively. It also uses internal queuing capabilities for entity
/// processing and requeuing.
/// </remarks>
/// <param name="logger">The logger.</param>
/// <param name="serviceProvider">The service provider used to resolve the controller and finalizers.</param>
/// <param name="operatorSettings">The operator settings.</param>
/// <param name="entityQueue">The queue used to requeue entities.</param>
/// <param name="controllerType">The type of the controller that reconciles the entities.</param>
/// <param name="client">The Kubernetes client.</param>
/// <param name="metrics">The operator metrics, or <c>null</c> when metrics are disabled.</param>
internal sealed class Reconciler<TEntity>(
    ILogger<Reconciler<TEntity>> logger,
    IServiceProvider serviceProvider,
    OperatorSettings operatorSettings,
    ITimedEntityQueue<TEntity> entityQueue,
    Type controllerType,
    IKubernetesClient client,
    OperatorMetrics? metrics = null)
    : IReconciler<TEntity>
    where TEntity : IKubernetesObject<V1ObjectMeta>
{
    public async Task<ReconciliationResult<TEntity>> Reconcile(ReconciliationContext<TEntity> reconciliationContext, CancellationToken cancellationToken)
    {
        var result = reconciliationContext.EventType switch
        {
            ReconciliationType.Added or ReconciliationType.Modified =>
                reconciliationContext.Entity switch
                {
                    { Metadata.DeletionTimestamp: null }
                        => await ReconcileEntity(reconciliationContext.Entity, cancellationToken),
                    { Metadata: { DeletionTimestamp: not null, Finalizers.Count: > 0 } }
                        => await ReconcileFinalizersSequential(reconciliationContext.Entity, cancellationToken),
                    _ => ReconciliationResult<TEntity>.Success(reconciliationContext.Entity),
                },
            ReconciliationType.Deleted =>
                await ReconcileDeletion(reconciliationContext, cancellationToken),
            _ => throw new NotSupportedException($"Reconciliation event type {reconciliationContext.EventType} is not supported!"),
        };

        if (result.RequeueAfter.HasValue)
        {
            var scheduled = await entityQueue
                .Enqueue(
                    result.Entity,
                    reconciliationContext.EventType,
                    ReconciliationTriggerSource.Operator,
                    queueIn: result.RequeueAfter.Value,
                    retryCount: 0,
                    cancellationToken);

            // Only count the requeue when it was actually scheduled. A leadership-aware queue with suspended
            // intake (leadership just lost) drops the entry and returns false.
            if (scheduled)
            {
                metrics?.RecordRequeue(typeof(TEntity).Name, "operator_requeue");
            }
        }

        return result;
    }

    private async Task<ReconciliationResult<TEntity>> ReconcileDeletion(ReconciliationContext<TEntity> reconciliationContext, CancellationToken cancellationToken)
    {
        await using var scope = CreateReconciliationScope();
        var controller = ResolveController(scope);
        return await controller.DeletedAsync(reconciliationContext.Entity, cancellationToken);
    }

    private async Task<ReconciliationResult<TEntity>> ReconcileEntity(TEntity entity, CancellationToken cancellationToken)
    {
        await using var scope = CreateReconciliationScope();

        if (operatorSettings.AutoAttachFinalizers)
        {
            var registrations = scope.ServiceProvider.GetServices<EntityFinalizerRegistration<TEntity>>();

            var anyFinalizerAdded = false;
            foreach (var registration in registrations)
            {
                anyFinalizerAdded = entity.AddFinalizer(registration.Identifier) || anyFinalizerAdded;
            }

            if (anyFinalizerAdded)
            {
                entity = await client.UpdateAsync(entity, cancellationToken);
            }
        }

        var controller = ResolveController(scope);
        return await controller.ReconcileAsync(entity, cancellationToken);
    }

    private async Task<ReconciliationResult<TEntity>> ReconcileFinalizersSequential(TEntity entity, CancellationToken cancellationToken)
    {
        await using var scope = CreateReconciliationScope();

        // the condition to call ReconcileFinalizersSequentialAsync is:
        // { Metadata: { DeletionTimestamp: not null, Finalizers.Count: > 0 } }
        // which implies that there is at least a single finalizer
        var identifier = entity.Finalizers()[0];

        if (scope.ServiceProvider.GetKeyedService<IEntityFinalizer<TEntity>>(identifier) is not
            { } finalizer)
        {
            logger
                .LogInformation(
                    """Entity "{Identifier}" is finalizing but this operator has no registered finalizers for the identifier "{FinalizerIdentifier}".""",
                    entity.ToIdentifierString(),
                    identifier);
            return ReconciliationResult<TEntity>.Success(entity);
        }

        var result = await finalizer.FinalizeAsync(entity, cancellationToken);

        if (!result.IsSuccess)
        {
            return result;
        }

        entity = result.Entity;

        if (operatorSettings.AutoDetachFinalizers && entity.RemoveFinalizer(identifier))
        {
            // FinalizeAsync completed successfully – removing the finalizer entry from the entity
            // is a commit step that must not be cancelled. If the operator shuts down between
            // FinalizeAsync and this UpdateAsync, the entity would be stuck in finalizer-limbo
            // and could never be deleted by Kubernetes until the operator restarts and re-runs
            // the full finalization again (which may or may not be idempotent in user code).
            entity = await client.UpdateAsync(entity, CancellationToken.None);
        }

        logger
            .LogInformation(
                """Entity "{Identifier}" finalized with "{FinalizerIdentifier}".""",
                entity.ToIdentifierString(),
                identifier);

        return ReconciliationResult<TEntity>.Success(entity, result.RequeueAfter);
    }

    // Creates the DI scope for a reconciliation and publishes this pipeline's queue to the scoped
    // ActivePipelineQueue holder, so an EntityQueue<TEntity> delegate resolved inside the scope routes
    // requeues back into the pipeline the reconciliation originated from.
    private AsyncServiceScope CreateReconciliationScope()
    {
        var scope = serviceProvider.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ActivePipelineQueue<TEntity>>().Current = entityQueue;
        return scope;
    }

    // The controller is resolved by its concrete type: multiple controllers may be registered for the same
    // entity type (each in its own pipeline), so resolving IEntityController<TEntity> would be ambiguous.
    private IEntityController<TEntity> ResolveController(AsyncServiceScope scope) =>
        (IEntityController<TEntity>)scope.ServiceProvider.GetRequiredService(controllerType);
}
