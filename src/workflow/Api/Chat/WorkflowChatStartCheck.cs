// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Connections;

using Microsoft.AspNetCore.Authentication;

namespace GoldBull.Workflow.Api.Chat;

/// <summary>Stops a host whose chat approvals cannot work, whether or not it maps their routes.</summary>
/// <param name="services">The services of the host.</param>
/// <param name="options">The chat approval settings.</param>
internal sealed class WorkflowChatStartCheck(IServiceProvider services, WorkflowChatApprovalOptions options) : IHostedService
{
	/// <inheritdoc/>
	/// <exception cref="InvalidOperationException">
	/// No chat service is set, the connection services or a named connection are missing, or Teams is set without the
	/// authentication scheme of its bot.
	/// </exception>
	public async Task StartAsync(CancellationToken cancellationToken)
	{
		if (options.Slack is null && options.Teams is null)
		{
			throw new InvalidOperationException("Chat approvals name neither Slack nor Teams. Set one, or remove AddWorkflowChatApprovals.");
		}

		AsyncServiceScope scope = services.CreateAsyncScope();
		await using (scope.ConfigureAwait(false))
		{
			if (scope.ServiceProvider.GetService<IConnectionSource>() is not { } connections
				|| scope.ServiceProvider.GetService<IConnectionSecrets>() is null)
			{
				throw new InvalidOperationException("Chat approvals need the connection services. Call AddConnections.");
			}

			await CheckConnectionAsync(connections, nameof(WorkflowChatApprovalOptions.Slack), options.Slack, cancellationToken).ConfigureAwait(false);
			await CheckConnectionAsync(connections, nameof(WorkflowChatApprovalOptions.Teams), options.Teams, cancellationToken).ConfigureAwait(false);

			if (options.Teams is not null
				&& (scope.ServiceProvider.GetService<IAuthenticationSchemeProvider>() is not { } schemes
					|| await schemes.GetSchemeAsync(WorkflowChatSchemes.TEAMS).ConfigureAwait(false) is null))
			{
				throw new InvalidOperationException($"Chat approvals from Teams need the authentication scheme '{WorkflowChatSchemes.TEAMS}', which is not registered.");
			}
		}
	}

	/// <inheritdoc/>
	public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

	private static async Task CheckConnectionAsync(IConnectionSource connections, string service, WorkflowChatProviderOptions? provider, CancellationToken cancellationToken)
	{
		if (provider is null)
		{
			return;
		}

		if (string.IsNullOrWhiteSpace(provider.Connection))
		{
			throw new InvalidOperationException($"Chat approvals: {service}:{nameof(WorkflowChatProviderOptions.Connection)} is blank. Name the connection of the app.");
		}

		if (await connections.GetAsync(provider.Connection, cancellationToken).ConfigureAwait(false) is null)
		{
			throw new InvalidOperationException($"Chat approvals: {service} names the connection '{provider.Connection}', which is not configured.");
		}
	}
}
