// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information.

using KubeOps.Abstractions.Certificates;
using KubeOps.Abstractions.Webhooks;
using KubeOps.KubernetesClient;
using KubeOps.Operator.Web.Webhooks;

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace KubeOps.Operator.Web.Certificates;

internal sealed class CertificateWebhookService(ILogger<CertificateWebhookService> logger, IKubernetesClient client, WebhookLoader loader, WebhookConfig config, ICertificateProvider provider, IWebhookConfigurationFactory webhookConfigurationFactory)
    : WebhookServiceBase(
        client,
        loader,
        new Uri($"https://{config.Hostname}:{config.Port}"),
        provider.Root.Certificate.EncodeToPemBytes(),
        webhookConfigurationFactory), IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        logger.LogDebug("Registering webhooks");
        await RegisterAll(cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        provider.Dispose();
        return Task.CompletedTask;
    }
}
