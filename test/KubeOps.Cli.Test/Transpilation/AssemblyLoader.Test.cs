// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information.

using System.Reflection;

using FluentAssertions;

using k8s.Models;

using KubeOps.Abstractions.Entities;
using KubeOps.Cli.Generators;
using KubeOps.Cli.Transpilation;
using KubeOps.Operator.Web.Webhooks.Admission.Validation;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace KubeOps.Cli.Test.Transpilation;

[Trait(TestTrait.Category, TestCategory.UnitTest)]
[Trait(TestTrait.Area, TestArea.Cli)]
public sealed class AssemblyLoaderTest
{
    [Fact]
    public void Should_Not_Inspect_Assemblies_Loaded_From_The_Cli_Directory()
    {
        using var parser = CreateParser("""
            using k8s.Models;

            [KubernetesEntity(Group = "testing.dev", ApiVersion = "v1", Kind = "AssemblyLoaderTestEntity")]
            internal sealed class AssemblyLoaderTestEntity;
            """);

        // Utilities.GetContextType falls back to LoadFromAssemblyPath for types that only exist in the CLI.
        parser.LoadFromAssemblyPath(typeof(RbacGenerator).Assembly.Location);

        var inspect = () =>
        {
            parser.GetRbacAttributes().ToList();
            parser.GetValidatedEntities().ToList();
            parser.GetMutatedEntities().ToList();
            parser.GetConvertedEntities().ToList();
        };

        inspect.Should().NotThrow();
        parser.GetEntities().Should().ContainSingle().Which.Name.Should().Be("AssemblyLoaderTestEntity");
    }

    [Fact]
    public void Should_Find_Webhooks_Derived_From_An_Intermediate_Base_Class()
    {
        using var parser = CreateParser("""
            using k8s;
            using k8s.Models;

            using KubeOps.Abstractions.Entities;
            using KubeOps.Operator.Web.Webhooks.Admission.Mutation;
            using KubeOps.Operator.Web.Webhooks.Admission.Validation;

            [KubernetesEntity(Group = "testing.dev", ApiVersion = "v1", Kind = "WebhookTestEntity")]
            public sealed class V1WebhookTestEntity : CustomKubernetesEntity;

            public abstract class AuditedValidationWebhook<TEntity> : ValidationWebhook<TEntity>
                where TEntity : IKubernetesObject<V1ObjectMeta>;

            public sealed class IndirectValidator : AuditedValidationWebhook<V1WebhookTestEntity>
            {
                public override ValidationResult Create(V1WebhookTestEntity entity, bool dryRun) => Success();
            }

            public abstract class AuditedMutationWebhook<TEntity> : MutationWebhook<TEntity>
                where TEntity : IKubernetesObject<V1ObjectMeta>;

            public sealed class IndirectMutator : AuditedMutationWebhook<V1WebhookTestEntity>
            {
                public override MutationResult<V1WebhookTestEntity> Update(
                    V1WebhookTestEntity oldEntity,
                    V1WebhookTestEntity newEntity,
                    bool dryRun) => NoChanges();
            }
            """);

        var validator = parser.GetValidatedEntities().Should().ContainSingle().Subject;
        validator.Webhook.Name.Should().Be("IndirectValidator");
        validator.Metadata.Kind.Should().Be("WebhookTestEntity");
        validator.WebhookPath.Should().Be("/validate/v1webhooktestentity");
        validator.GetOperations().Should().Equal("CREATE");

        var mutator = parser.GetMutatedEntities().Should().ContainSingle().Subject;
        mutator.Webhook.Name.Should().Be("IndirectMutator");
        mutator.Metadata.Kind.Should().Be("WebhookTestEntity");
        mutator.WebhookPath.Should().Be("/mutate/v1webhooktestentity");
        mutator.GetOperations().Should().Equal("UPDATE");
    }

    [Theory]
    [InlineData("[ConversionWebhook(typeof(V1ConversionTestEntity))]", "/convert/testing.dev/conversiontestentitys")]
    [InlineData("[ConversionWebhook(\"custom.dev\", \"widgets\")]", "/convert/custom.dev/widgets")]
    [InlineData("", "/convert/testing.dev/conversiontestentitys")]
    public void Should_Take_The_Conversion_Webhook_Path_From_Its_Attribute(string attribute, string path)
    {
        using var parser = CreateParser($$"""
            using System.Collections.Generic;

            using k8s.Models;

            using KubeOps.Abstractions.Entities;
            using KubeOps.Operator.Web.Webhooks.Conversion;

            [KubernetesEntity(Group = "testing.dev", ApiVersion = "v1", Kind = "ConversionTestEntity")]
            public sealed class V1ConversionTestEntity : CustomKubernetesEntity;

            {{attribute}}
            public sealed class TestConversionWebhook : ConversionWebhook<V1ConversionTestEntity>
            {
                protected override IEnumerable<IEntityConverter<V1ConversionTestEntity>> Converters => [];
            }
            """);

        var webhook = parser.GetConvertedEntities().Should().ContainSingle().Subject;

        webhook.Metadata.Kind.Should().Be("ConversionTestEntity");
        webhook.WebhookPath.Should().Be(path);
    }

    [Fact]
    public void Should_Take_The_Conversion_Webhook_Path_From_The_Attribute_Of_A_Base_Class()
    {
        using var parser = CreateParser("""
            using System.Collections.Generic;

            using k8s.Models;

            using KubeOps.Abstractions.Entities;
            using KubeOps.Operator.Web.Webhooks.Conversion;

            [KubernetesEntity(Group = "testing.dev", ApiVersion = "v1", Kind = "ConversionTestEntity")]
            public sealed class V1ConversionTestEntity : CustomKubernetesEntity;

            [ConversionWebhook("custom.dev", "widgets")]
            public abstract class AuditedConversionWebhook : ConversionWebhook<V1ConversionTestEntity>;

            public sealed class TestConversionWebhook : AuditedConversionWebhook
            {
                protected override IEnumerable<IEntityConverter<V1ConversionTestEntity>> Converters => [];
            }
            """);

        parser.GetConvertedEntities().Should().ContainSingle()
            .Which.WebhookPath.Should().Be("/convert/custom.dev/widgets");
    }

    [Fact]
    public void Should_Take_The_Conversion_Webhook_Path_From_A_Route_Attribute()
    {
        using var parser = CreateParser("""
            using System.Collections.Generic;

            using k8s.Models;

            using KubeOps.Abstractions.Entities;
            using KubeOps.Operator.Web.Webhooks.Conversion;

            using Microsoft.AspNetCore.Mvc;

            [KubernetesEntity(Group = "testing.dev", ApiVersion = "v1", Kind = "ConversionTestEntity")]
            public sealed class V1ConversionTestEntity : CustomKubernetesEntity;

            [Route("/custom/convert")]
            public sealed class TestConversionWebhook : ConversionWebhook<V1ConversionTestEntity>
            {
                protected override IEnumerable<IEntityConverter<V1ConversionTestEntity>> Converters => [];
            }
            """);

        parser.GetConvertedEntities().Should().ContainSingle()
            .Which.WebhookPath.Should().Be("/custom/convert");
    }

    [Fact]
    public void Should_Take_The_Admission_Webhook_Paths_From_Their_Attributes()
    {
        using var parser = CreateParser("""
            using k8s;
            using k8s.Models;

            using KubeOps.Abstractions.Entities;
            using KubeOps.Operator.Web.Webhooks.Admission.Mutation;
            using KubeOps.Operator.Web.Webhooks.Admission.Validation;

            using Microsoft.AspNetCore.Mvc;

            [KubernetesEntity(Group = "testing.dev", ApiVersion = "v1", Kind = "WebhookTestEntity")]
            public sealed class V1WebhookTestEntity : CustomKubernetesEntity;

            [ValidationWebhook(typeof(V2WebhookTestEntity))]
            public abstract class AuditedValidationWebhook<TEntity> : ValidationWebhook<TEntity>
                where TEntity : IKubernetesObject<V1ObjectMeta>;

            [KubernetesEntity(Group = "testing.dev", ApiVersion = "v2", Kind = "WebhookTestEntity")]
            public sealed class V2WebhookTestEntity : CustomKubernetesEntity;

            public sealed class IndirectValidator : AuditedValidationWebhook<V1WebhookTestEntity>
            {
                public override ValidationResult Create(V1WebhookTestEntity entity, bool dryRun) => Success();
            }

            [Route("/custom/mutate")]
            public sealed class RoutedMutator : MutationWebhook<V1WebhookTestEntity>
            {
                public override MutationResult<V1WebhookTestEntity> Create(
                    V1WebhookTestEntity entity,
                    bool dryRun) => NoChanges();
            }
            """);

        parser.GetValidatedEntities().Should().ContainSingle()
            .Which.WebhookPath.Should().Be("/validate/v2webhooktestentity");
        parser.GetMutatedEntities().Should().ContainSingle()
            .Which.WebhookPath.Should().Be("/custom/mutate");
    }

    [Fact]
    public void Should_Reject_A_Webhook_Attribute_It_Cannot_Read_The_Route_Of()
    {
        using var parser = CreateParser("""
            using System;

            using k8s.Models;

            using KubeOps.Abstractions.Entities;
            using KubeOps.Operator.Web.Webhooks.Admission.Validation;

            [KubernetesEntity(Group = "testing.dev", ApiVersion = "v1", Kind = "WebhookTestEntity")]
            public sealed class V1WebhookTestEntity : CustomKubernetesEntity;

            public sealed class AuditedValidationWebhookAttribute()
                : ValidationWebhookAttribute(typeof(V1WebhookTestEntity));

            [AuditedValidationWebhook]
            public sealed class AuditedValidator : ValidationWebhook<V1WebhookTestEntity>
            {
                public override ValidationResult Create(V1WebhookTestEntity entity, bool dryRun) => Success();
            }
            """);

        var act = () => parser.GetValidatedEntities().ToList();

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*AuditedValidator*AuditedValidationWebhookAttribute*");
    }

    private static MetadataLoadContext CreateParser(string source)
    {
        var syntaxTree = CSharpSyntaxTree.ParseText(source, path: "AssemblyLoaderTest.cs");
        var referencePaths = GetReferencePaths().ToList();
        var compilation = CSharpCompilation.Create(
            $"AssemblyLoaderTestAssembly-{Guid.NewGuid():N}",
            [syntaxTree],
            referencePaths.Select(path => MetadataReference.CreateFromFile(path)),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var assemblyStream = new MemoryStream();
        compilation.Emit(assemblyStream).Diagnostics
            .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .Should().BeEmpty();

        // The resolver mirrors production: it only knows the inspected project's references, so resolving
        // anything the CLI itself is compiled against fails.
        var parser = new MetadataLoadContext(new PathAssemblyResolver(referencePaths
            .Where(path => !Path.GetFileName(path).StartsWith("Microsoft.CodeAnalysis", StringComparison.Ordinal))));
        parser.LoadFromByteArray(assemblyStream.ToArray());
        return parser;
    }

    private static IEnumerable<string> GetReferencePaths()
    {
        var trustedPlatformAssemblies = (string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")
            ?? throw new InvalidOperationException("Trusted platform assemblies are unavailable.");

        return trustedPlatformAssemblies.Split(Path.PathSeparator)
            .Concat([
                typeof(V1Namespace).Assembly.Location,
                typeof(CustomKubernetesEntity).Assembly.Location,
                typeof(ValidationWebhook<>).Assembly.Location,
            ])
            .Distinct(StringComparer.OrdinalIgnoreCase);
    }
}
