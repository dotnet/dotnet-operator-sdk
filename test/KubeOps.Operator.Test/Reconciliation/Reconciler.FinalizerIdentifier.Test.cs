// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information.

using FluentAssertions;

using KubeOps.Abstractions.Builder;
using KubeOps.Abstractions.Reconciliation;
using KubeOps.Abstractions.Reconciliation.Controller;
using KubeOps.Abstractions.Reconciliation.Finalizer;
using KubeOps.KubernetesClient;
using KubeOps.Operator.Queue;
using KubeOps.Operator.Reconciliation;
using KubeOps.Operator.Test.TestEntities;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

using Moq;

namespace KubeOps.Operator.Test.Reconciliation;

/// <summary>
/// Checks that the identifier a finalizer is registered with is the one that is attached to an entity and found
/// again when the entity is deleted. The operator is wired with the real <c>AddFinalizer</c> registration; only the
/// Kubernetes client is mocked.
/// </summary>
[Trait(TestTrait.Category, TestCategory.UnitTest)]
[Trait(TestTrait.Area, TestArea.Reconciliation)]
public sealed class ReconcilerFinalizerIdentifierTest
{
    // The identifier the source generator creates for FirstTestFinalizer: "{group}/{class name in lowercase}".
    private const string FirstGeneratedIdentifier = "operator.test/firsttestfinalizer";

    private readonly Mock<IKubernetesClient> _client = new();
    private readonly FinalizerCalls _calls = new();
    private readonly List<V1OperatorIntegrationTestEntity> _updates = [];

    public ReconcilerFinalizerIdentifierTest()
    {
        _client
            .Setup(c => c.UpdateAsync(It.IsAny<V1OperatorIntegrationTestEntity>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((V1OperatorIntegrationTestEntity entity, CancellationToken _) =>
            {
                _updates.Add(entity);
                return entity;
            });
    }

    [Fact]
    public async Task Auto_Attach_Should_Attach_The_Generated_Identifier()
    {
        var reconciler = CreateReconciler(b => b.AddFinalizer<FirstTestFinalizer, V1OperatorIntegrationTestEntity>(
            FirstGeneratedIdentifier));

        await reconciler.Reconcile(Modified(CreateEntity()), TestContext.Current.CancellationToken);

        _updates.Should().ContainSingle()
            .Which.Metadata.Finalizers.Should().Equal(FirstGeneratedIdentifier);
    }

    [Fact]
    public async Task Auto_Attach_Should_Not_Update_When_The_Identifier_Is_Already_Attached()
    {
        var reconciler = CreateReconciler(b => b.AddFinalizer<FirstTestFinalizer, V1OperatorIntegrationTestEntity>(
            FirstGeneratedIdentifier));
        var entity = CreateEntity(FirstGeneratedIdentifier);

        await reconciler.Reconcile(Modified(entity), TestContext.Current.CancellationToken);

        _updates.Should().BeEmpty();
    }

    [Fact]
    public async Task Auto_Attach_Disabled_Should_Not_Attach_Any_Identifier()
    {
        var reconciler = CreateReconciler(
            b => b.AddFinalizer<FirstTestFinalizer, V1OperatorIntegrationTestEntity>("operator.test/custom"),
            autoAttach: false);

        await reconciler.Reconcile(Modified(CreateEntity()), TestContext.Current.CancellationToken);

        _updates.Should().BeEmpty();
    }

    [Fact]
    public async Task Deletion_Should_Run_The_Finalizer_Attached_With_The_Generated_Identifier()
    {
        var reconciler = CreateReconciler(b => b.AddFinalizer<FirstTestFinalizer, V1OperatorIntegrationTestEntity>(
            FirstGeneratedIdentifier));

        await AttachAndDelete(reconciler);

        _calls.Should().Equal(nameof(FirstTestFinalizer));
        _updates.Last().Metadata.Finalizers.Should().BeEmpty();
    }

    [Fact]
    public async Task Manual_Attacher_Should_Attach_A_Custom_Identifier_That_Deletion_Finds()
    {
        var provider = CreateProvider(
            b => b.AddFinalizer<FirstTestFinalizer, V1OperatorIntegrationTestEntity>("operator.test/custom"),
            autoAttach: false);
        var attach = provider
            .GetRequiredService<EntityFinalizerAttacher<FirstTestFinalizer, V1OperatorIntegrationTestEntity>>();
        var reconciler = CreateReconciler(provider);

        var attached = await attach(CreateEntity(), TestContext.Current.CancellationToken);
        attached.Metadata.Finalizers.Should().Equal("operator.test/custom");

        await reconciler.Reconcile(Modified(MarkDeleted(attached)), TestContext.Current.CancellationToken);

        _calls.Should().Equal(nameof(FirstTestFinalizer));
    }

    [Fact]
    public async Task Auto_Attach_Should_Attach_A_Custom_Identifier()
    {
        var reconciler = CreateReconciler(b => b.AddFinalizer<FirstTestFinalizer, V1OperatorIntegrationTestEntity>(
            "operator.test/custom"));

        await reconciler.Reconcile(Modified(CreateEntity()), TestContext.Current.CancellationToken);

        _updates.Should().ContainSingle()
            .Which.Metadata.Finalizers.Should().Equal("operator.test/custom");
    }

    [Fact]
    public async Task Deletion_Should_Run_The_Finalizer_Attached_With_A_Custom_Identifier()
    {
        var reconciler = CreateReconciler(b => b.AddFinalizer<FirstTestFinalizer, V1OperatorIntegrationTestEntity>(
            "operator.test/custom"));

        await AttachAndDelete(reconciler);

        _calls.Should().Equal(nameof(FirstTestFinalizer));
        _updates.Last().Metadata.Finalizers.Should().BeEmpty();
    }

    [Fact]
    public async Task Auto_Attach_Should_Attach_All_Custom_Identifiers_In_Registration_Order()
    {
        // The example in src/KubeOps.Operator/README.md.
        var reconciler = CreateReconciler(b => b
            .AddFinalizer<FirstTestFinalizer, V1OperatorIntegrationTestEntity>("first")
            .AddFinalizer<SecondTestFinalizer, V1OperatorIntegrationTestEntity>("second"));

        await reconciler.Reconcile(Modified(CreateEntity()), TestContext.Current.CancellationToken);

        _updates.Should().ContainSingle()
            .Which.Metadata.Finalizers.Should().Equal("first", "second");
    }

    [Fact]
    public async Task Finalizer_Registered_Under_Two_Identifiers_Should_Run_Once_Per_Identifier()
    {
        // RegisterComponents() plus an own AddFinalizer call for the same class.
        var reconciler = CreateReconciler(b => b
            .AddFinalizer<FirstTestFinalizer, V1OperatorIntegrationTestEntity>(FirstGeneratedIdentifier)
            .AddFinalizer<FirstTestFinalizer, V1OperatorIntegrationTestEntity>("operator.test/custom"));

        await AttachAndDelete(reconciler);
        await reconciler.Reconcile(Modified(_updates.Last()), TestContext.Current.CancellationToken);

        _updates.First().Metadata.Finalizers.Should().BeEmpty();
        _calls.Should().Equal(nameof(FirstTestFinalizer), nameof(FirstTestFinalizer));
    }

    private static ReconciliationContext<V1OperatorIntegrationTestEntity> Modified(
        V1OperatorIntegrationTestEntity entity)
        => ReconciliationContext<V1OperatorIntegrationTestEntity>.CreateFor(
            entity,
            ReconciliationType.Modified,
            ReconciliationTriggerSource.ApiServer);

    private static V1OperatorIntegrationTestEntity CreateEntity(params string[] finalizers)
        => new()
        {
            Metadata = new()
            {
                Name = "test-entity",
                NamespaceProperty = "default",
                Uid = Guid.NewGuid().ToString(),
                Generation = 1,
                Finalizers = [.. finalizers],
            },
        };

    private static V1OperatorIntegrationTestEntity MarkDeleted(V1OperatorIntegrationTestEntity entity)
    {
        entity.Metadata.DeletionTimestamp = DateTime.UtcNow;
        return entity;
    }

    // Reconciles a new entity (auto-attach), then the same entity with a deletion timestamp.
    private async Task AttachAndDelete(Reconciler<V1OperatorIntegrationTestEntity> reconciler)
    {
        await reconciler.Reconcile(Modified(CreateEntity()), TestContext.Current.CancellationToken);
        var attached = _updates.Should().ContainSingle().Subject;

        await reconciler.Reconcile(Modified(MarkDeleted(attached)), TestContext.Current.CancellationToken);
    }

    private Reconciler<V1OperatorIntegrationTestEntity> CreateReconciler(
        Action<IOperatorBuilder> registerFinalizers,
        bool autoAttach = true)
        => CreateReconciler(CreateProvider(registerFinalizers, autoAttach));

    private Reconciler<V1OperatorIntegrationTestEntity> CreateReconciler(IServiceProvider provider)
        => new(
            NullLogger<Reconciler<V1OperatorIntegrationTestEntity>>.Instance,
            provider,
            provider.GetRequiredService<OperatorSettings>(),
            Mock.Of<ITimedEntityQueue<V1OperatorIntegrationTestEntity>>(),
            typeof(TestController),
            _client.Object);

    private ServiceProvider CreateProvider(Action<IOperatorBuilder> registerFinalizers, bool autoAttach)
    {
        var services = new ServiceCollection().AddLogging();
        var builder = services
            .AddKubernetesOperator(s => s.AutoAttachFinalizers = autoAttach)
            .AddController<TestController, V1OperatorIntegrationTestEntity>();
        registerFinalizers(builder);

        services.AddSingleton(_client.Object);
        services.AddSingleton(_calls);
        return services.BuildServiceProvider();
    }

    private sealed class FinalizerCalls : List<string>;

    private sealed class TestController : IEntityController<V1OperatorIntegrationTestEntity>
    {
        public Task<ReconciliationResult<V1OperatorIntegrationTestEntity>> ReconcileAsync(
            V1OperatorIntegrationTestEntity entity,
            CancellationToken cancellationToken)
            => Task.FromResult(ReconciliationResult<V1OperatorIntegrationTestEntity>.Success(entity));

        public Task<ReconciliationResult<V1OperatorIntegrationTestEntity>> DeletedAsync(
            V1OperatorIntegrationTestEntity entity,
            CancellationToken cancellationToken)
            => Task.FromResult(ReconciliationResult<V1OperatorIntegrationTestEntity>.Success(entity));
    }

    private sealed class FirstTestFinalizer(FinalizerCalls calls) : IEntityFinalizer<V1OperatorIntegrationTestEntity>
    {
        public Task<ReconciliationResult<V1OperatorIntegrationTestEntity>> FinalizeAsync(
            V1OperatorIntegrationTestEntity entity,
            CancellationToken cancellationToken)
        {
            calls.Add(nameof(FirstTestFinalizer));
            return Task.FromResult(ReconciliationResult<V1OperatorIntegrationTestEntity>.Success(entity));
        }
    }

    private sealed class SecondTestFinalizer : IEntityFinalizer<V1OperatorIntegrationTestEntity>
    {
        public Task<ReconciliationResult<V1OperatorIntegrationTestEntity>> FinalizeAsync(
            V1OperatorIntegrationTestEntity entity,
            CancellationToken cancellationToken)
            => Task.FromResult(ReconciliationResult<V1OperatorIntegrationTestEntity>.Success(entity));
    }
}
