// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api;

public static partial class WorkflowApiServiceCollectionExtensions
{
	/// <summary>Adds what deciding approvals from chat services needs. Opt-in.</summary>
	/// <param name="services">The service collection to configure.</param>
	/// <param name="options">Which chat services may decide, with which connection, from which tenants and for which task hubs.</param>
	/// <returns><paramref name="services"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// Call it with <see cref="AddWorkflowApi"/>, whose decide policy judges a chat user, register the connection
	/// services with <c>AddConnections</c> and an <see cref="IWorkflowChatUserMapper"/>. Without a mapper every chat
	/// decision is refused.
	/// </para>
	/// <para>
	/// The host fails at start without the connection services, with no chat service set, with a connection that is not
	/// configured, and with Teams set but no authentication scheme for its bot.
	/// </para>
	/// </remarks>
	public static IServiceCollection AddWorkflowChatApprovals(this IServiceCollection services, WorkflowChatApprovalOptions options)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(options);

		services.AddSingleton(options);
		services.AddMetrics();
		services.TryAddSingleton<WorkflowChatApprovalService>();
		// Its own handler and no client factory, whose request logging would write the response address.
		services.TryAddSingleton(static _ => new SlackChatReplyClient(OutboundAddressGuard.CreateHandler(new OutboundAddressGuardOptions())));
		services.AddHostedService<WorkflowChatStartCheck>();

		return services;
	}
}
