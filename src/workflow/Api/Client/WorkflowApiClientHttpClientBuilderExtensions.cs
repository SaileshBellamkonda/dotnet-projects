// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace GoldBull.Workflow.Api.Client;

/// <summary>
/// Puts the request timeout of the workflow API clients into the handler pipeline of a named client.
/// </summary>
public static class WorkflowApiClientHttpClientBuilderExtensions
{
	/// <summary>
	/// Adds <see cref="WorkflowApiTimeoutHandler"/> to a client and leaves its <see cref="HttpClient.Timeout"/> infinite, so that
	/// <see cref="WorkflowApiClientOptions.RequestTimeout"/> is the one limit on how long a request waits for the API.
	/// </summary>
	/// <param name="builder">The builder of the client to limit.</param>
	/// <returns><paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// Registered already by the <c>AddWorkflowApiClient</c>, <c>AddWorkflowAdminApiClient</c> and
	/// <c>AddWorkflowApprovalApiClient</c> methods and by <c>AddWorkflowUi</c>, so a host calls it only for a client of its own
	/// that it builds from the same API. Call it once per named client: a second call would put the handler in the
	/// pipeline twice.
	/// </para>
	/// <para>
	/// The timeouts, <see cref="WorkflowApiClientOptions.RequestTimeout"/> and <see cref="WorkflowApiClientOptions.LongRequestTimeout"/>,
	/// are read from <see cref="IOptions{TOptions}"/> of <see cref="WorkflowApiClientOptions"/> when the pipeline is built,
	/// which fails with an <see cref="OptionsValidationException"/> for a value that is not accepted. The clock is
	/// the <see cref="TimeProvider"/> of the container, or <see cref="TimeProvider.System"/> without one. The handler goes
	/// outside the handlers added later, so the limit covers them as well.
	/// </para>
	/// </remarks>
	public static IHttpClientBuilder AddWorkflowApiRequestTimeout(this IHttpClientBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		builder.Services.AddOptions<WorkflowApiClientOptions>();
		builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<WorkflowApiClientOptions>>(new WorkflowApiClientOptionsValidator()));

		return builder
			.ConfigureHttpClient(static client => client.Timeout = Timeout.InfiniteTimeSpan)
			.AddHttpMessageHandler(static provider =>
			{
				WorkflowApiClientOptions options = provider.GetRequiredService<IOptions<WorkflowApiClientOptions>>().Value;

				return new WorkflowApiTimeoutHandler(options.RequestTimeout, options.LongRequestTimeout, provider.GetService<TimeProvider>());
			});
	}
}
