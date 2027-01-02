// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>
/// Registers the workflow REST API client.
/// </summary>
public static class WorkflowApiClientServiceCollectionExtensions
{
	/// <summary>
	/// Adds an <see cref="IWorkflowApiClient"/> bound to a base address.
	/// </summary>
	/// <param name="services">The service collection to add to.</param>
	/// <param name="baseAddress">The API's base address.</param>
	/// <param name="configureClient">An optional hook to configure the underlying <see cref="HttpClient"/>, typically to attach a bearer token.</param>
	/// <returns>The Refit builder, so a caller can add handlers.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="baseAddress"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <strong>No authentication is attached here, deliberately.</strong> The API expects a JWT bearer token, but
	/// how one is obtained differs per caller — a browser client uses the authorization code flow with PKCE, a
	/// service uses its own credentials. Baking either in would make this client usable by only one of them, so
	/// <paramref name="configureClient"/> and the returned builder are where a caller attaches its own handler.
	/// <para>
	/// The serializer settings are those of <see cref="WorkflowApiClientFactory"/>, and a path on
	/// <paramref name="baseAddress"/> is kept in front of every route.
	/// </para>
	/// <para>
	/// A request that the API does not answer within <see cref="WorkflowApiClientOptions.RequestTimeout"/>, 30 seconds unless
	/// configured, fails with an <see cref="HttpRequestException"/> whose inner exception is a
	/// <see cref="WorkflowApiTimeoutException"/>; see <see cref="WorkflowApiTimeoutHandler"/>. The operations that run long on
	/// the server wait for <see cref="WorkflowApiClientOptions.LongRequestTimeout"/>, 10 minutes unless configured. The <see cref="HttpClient.Timeout"/> of the client is left infinite
	/// before <paramref name="configureClient"/> runs, which can set one of its own. Set the options in the container, for
	/// example with <c>services.Configure&lt;WorkflowApiClientOptions&gt;</c>.
	/// </para>
	/// <para>
	/// The client writes no request records. The default loggers of <see cref="IHttpClientFactory"/> write header values, the
	/// bearer token among them, into their records, so they are removed. A host that wants them back calls
	/// <c>AddDefaultLogger()</c> on the returned builder.
	/// </para>
	/// </remarks>
	public static IHttpClientBuilder AddWorkflowApiClient(
		this IServiceCollection services,
		Uri baseAddress,
		Action<HttpClient>? configureClient = null)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(baseAddress);

		return Configure(services.AddRefitGeneratedClient<IWorkflowApiClient>(WorkflowApiClientFactory.CreateSettings()), baseAddress, configureClient);
	}

	/// <summary>
	/// Adds an <see cref="IWorkflowAdminApiClient"/> bound to a base address.
	/// </summary>
	/// <param name="services">The service collection to add to.</param>
	/// <param name="baseAddress">The API's base address.</param>
	/// <param name="configureClient">An optional hook to configure the underlying <see cref="HttpClient"/>, typically to attach a bearer token.</param>
	/// <returns>The Refit builder, so a caller can add handlers.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="baseAddress"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Registered apart from <see cref="AddWorkflowApiClient"/>, so only a host that administers the deployment has it.
	/// The credential has to be a bearer token carrying <see cref="WorkflowApiPolicyNames.ADMIN"/>; nothing is attached
	/// here. The request timeout applies as it does to <see cref="AddWorkflowApiClient"/>, and so does the removal of the
	/// loggers of <see cref="IHttpClientFactory"/>; <c>AddDefaultLogger()</c> on the returned builder adds them back.
	/// </remarks>
	public static IHttpClientBuilder AddWorkflowAdminApiClient(
		this IServiceCollection services,
		Uri baseAddress,
		Action<HttpClient>? configureClient = null)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(baseAddress);

		return Configure(services.AddRefitGeneratedClient<IWorkflowAdminApiClient>(WorkflowApiClientFactory.CreateSettings()), baseAddress, configureClient);
	}

	/// <summary>
	/// Adds an <see cref="IWorkflowApprovalApiClient"/> bound to a base address.
	/// </summary>
	/// <param name="services">The service collection to add to.</param>
	/// <param name="baseAddress">The API's base address.</param>
	/// <param name="configureClient">An optional hook to configure the underlying <see cref="HttpClient"/>, typically to attach a bearer token.</param>
	/// <returns>The Refit builder, so a caller can add handlers.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="baseAddress"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Registered apart from <see cref="AddWorkflowApiClient"/>, because the API serves approval routes only when its host
	/// maps them. Deciding needs a signed-in user's bearer token; nothing is attached here. The request timeout applies as it
	/// does to <see cref="AddWorkflowApiClient"/>, and so does the removal of the loggers of <see cref="IHttpClientFactory"/>;
	/// <c>AddDefaultLogger()</c> on the returned builder adds them back.
	/// </remarks>
	public static IHttpClientBuilder AddWorkflowApprovalApiClient(
		this IServiceCollection services,
		Uri baseAddress,
		Action<HttpClient>? configureClient = null)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(baseAddress);

		return Configure(services.AddRefitGeneratedClient<IWorkflowApprovalApiClient>(WorkflowApiClientFactory.CreateSettings()), baseAddress, configureClient);
	}

	/// <summary>
	/// Adds an <see cref="IWorkflowScheduleApiClient"/> bound to a base address.
	/// </summary>
	/// <param name="services">The service collection to add to.</param>
	/// <param name="baseAddress">The API's base address.</param>
	/// <param name="configureClient">An optional hook to configure the underlying <see cref="HttpClient"/>, typically to attach a credential.</param>
	/// <returns>The Refit builder, so a caller can add handlers.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="baseAddress"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Registered apart from <see cref="AddWorkflowApiClient"/>, because the API serves schedule routes only when its host
	/// maps them. Nothing is attached for authentication. The request timeout applies as it does to
	/// <see cref="AddWorkflowApiClient"/>, and so does the removal of the loggers of <see cref="IHttpClientFactory"/>;
	/// <c>AddDefaultLogger()</c> on the returned builder adds them back.
	/// </remarks>
	public static IHttpClientBuilder AddWorkflowScheduleApiClient(
		this IServiceCollection services,
		Uri baseAddress,
		Action<HttpClient>? configureClient = null)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(baseAddress);

		return Configure(services.AddRefitGeneratedClient<IWorkflowScheduleApiClient>(WorkflowApiClientFactory.CreateSettings()), baseAddress, configureClient);
	}

	/// <summary>
	/// Adds an <see cref="IWorkflowLimitApiClient"/> bound to a base address.
	/// </summary>
	/// <param name="services">The service collection to add to.</param>
	/// <param name="baseAddress">The API's base address.</param>
	/// <param name="configureClient">An optional hook to configure the underlying <see cref="HttpClient"/>, typically to attach a credential.</param>
	/// <returns>The Refit builder, so a caller can add handlers.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="baseAddress"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Registered apart from <see cref="AddWorkflowApiClient"/>, because the API serves limit routes only when its host
	/// maps them. Nothing is attached for authentication. The request timeout applies as it does to
	/// <see cref="AddWorkflowApiClient"/>, and so does the removal of the loggers of <see cref="IHttpClientFactory"/>;
	/// <c>AddDefaultLogger()</c> on the returned builder adds them back, and they write request addresses, which carry
	/// fairness keys.
	/// </remarks>
	public static IHttpClientBuilder AddWorkflowLimitApiClient(
		this IServiceCollection services,
		Uri baseAddress,
		Action<HttpClient>? configureClient = null)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(baseAddress);

		return Configure(services.AddRefitGeneratedClient<IWorkflowLimitApiClient>(WorkflowApiClientFactory.CreateSettings()), baseAddress, configureClient);
	}

	/// <summary>Registers <see cref="IWorkflowConnectorApiClient"/>.</summary>
	/// <param name="services">The <see cref="IServiceCollection"/> to add it to.</param>
	/// <param name="baseAddress">The address of the workflow API.</param>
	/// <param name="configureClient">Further settings of the <see cref="HttpClient"/>.</param>
	/// <returns>The builder of the client, to add authentication to.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> or <paramref name="baseAddress"/> is <see langword="null"/>.</exception>
	public static IHttpClientBuilder AddWorkflowConnectorApiClient(
		this IServiceCollection services,
		Uri baseAddress,
		Action<HttpClient>? configureClient = null)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(baseAddress);

		return Configure(services.AddRefitGeneratedClient<IWorkflowConnectorApiClient>(WorkflowApiClientFactory.CreateSettings()), baseAddress, configureClient);
	}

	/// <summary>Applies what every client of the workflow API shares: the request timeout, no request logging, and the address.</summary>
	/// <param name="builder">The builder of the client.</param>
	/// <param name="baseAddress">The address of the API.</param>
	/// <param name="configureClient">Further configuration of the <see cref="HttpClient"/>, or <see langword="null"/>.</param>
	/// <returns>The builder.</returns>
	private static IHttpClientBuilder Configure(IHttpClientBuilder builder, Uri baseAddress, Action<HttpClient>? configureClient)
		=> builder
			.AddWorkflowApiRequestTimeout()
			.RemoveAllLoggers()
			.ConfigureHttpClient(client =>
			{
				client.BaseAddress = baseAddress;
				configureClient?.Invoke(client);
			});
}
