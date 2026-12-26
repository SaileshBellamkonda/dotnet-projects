// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Connections;
using GoldBull.Json.JmesPath;

namespace GoldBull.Workflow.Api.Webhooks;

/// <summary>One configured hook with what is needed to verify its deliveries.</summary>
/// <param name="Name">The name as configured, which the delivery key and the instance id use however the route spells it.</param>
/// <param name="Options">The configuration.</param>
/// <param name="Scheme">The scheme that verifies the deliveries.</param>
/// <param name="SecretDefinition">The definition the secrets are read from.</param>
internal sealed record WebhookHook(string Name, WorkflowWebhookOptions Options, IWorkflowWebhookSignatureScheme Scheme, ConnectionDefinition SecretDefinition)
{
	/// <summary>Gets the parsed filter, or <see langword="null"/>.</summary>
	public JmesPathExpression? Filter { get; } = Parse(Options.Filter);

	/// <summary>Gets the parsed input projection, or <see langword="null"/>.</summary>
	public JmesPathExpression? Input { get; } = Parse(Options.Input);

	/// <summary>Gets the parsed instance id expression, or <see langword="null"/>.</summary>
	public JmesPathExpression? InstanceId { get; } = Parse(Options.InstanceIdExpression);

	/// <summary>Judges the headers of a delivery before its secrets are read and its body arrives.</summary>
	/// <param name="request">The delivery, with no body and no secrets yet.</param>
	/// <returns><see langword="false"/> when the delivery cannot verify.</returns>
	public bool CheckHeaders(WorkflowWebhookRequest request) => AllowsTransport(request) && Scheme.CheckHeaders(request);

	/// <summary>Verifies a delivery with the scheme of the hook, refusing a token sent over plain HTTP unless the hook allows it.</summary>
	/// <param name="request">The delivery.</param>
	/// <returns>The verdict.</returns>
	public WorkflowWebhookVerification Verify(WorkflowWebhookRequest request)
		=> AllowsTransport(request) ? Scheme.Verify(request) : WorkflowWebhookVerification.Refused;

	private bool AllowsTransport(WorkflowWebhookRequest request)
		=> !Scheme.VerifiesHeadersOnly || Options.AllowInsecureTransport || string.Equals(request.Url.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal);

	private static JmesPathExpression? Parse(string? expression) => expression is null ? null : JmesPathExpression.Parse(expression);
}

/// <summary>
/// The configured hooks, joined to the built-in and the registered schemes. Building it refuses what only the services of
/// the host can show, so the host fails at start.
/// </summary>
internal sealed class WebhookHooks
{
	/// <summary>The connection type of the definition a hook's secrets are read from.</summary>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores",
		Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
	internal const string SECRET_TYPE = "webhook";

	private readonly Dictionary<string, WebhookHook> _hooks = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>Initializes a new instance of the <see cref="WebhookHooks"/> class.</summary>
	/// <param name="options">The API options.</param>
	/// <param name="registered">The schemes of the host.</param>
	/// <param name="secrets">The connection secrets, or <see langword="null"/> when the host registered none.</param>
	/// <exception cref="InvalidOperationException">A hook cannot be served.</exception>
	public WebhookHooks(WorkflowApiOptions options, IEnumerable<IWorkflowWebhookSignatureScheme> registered, IConnectionSecrets? secrets = null)
	{
		if (options.Webhooks.Count > 0 && secrets is null)
		{
			throw new InvalidOperationException(
				$"{WorkflowApiOptions.SECTION_NAME}:Webhooks needs the connection services, which read the secrets: call AddConnectionSecrets or AddConnections.");
		}

		Secrets = secrets;
		Dictionary<string, IWorkflowWebhookSignatureScheme> schemes = BuildSchemes(registered);

		foreach ((string name, WorkflowWebhookOptions hook) in options.Webhooks)
		{
			string section = $"{WorkflowApiOptions.SECTION_NAME}:Webhooks:{name}";
			if (!schemes.TryGetValue(hook.Scheme, out IWorkflowWebhookSignatureScheme? scheme))
			{
				throw new InvalidOperationException($"{section}: Scheme names no scheme.");
			}

			if (hook.AllowedHeaders.FirstOrDefault(header => scheme.SecretHeaders.Contains(header, StringComparer.OrdinalIgnoreCase)) is { } secretHeader)
			{
				throw new InvalidOperationException($"{section}: AllowedHeaders must not name '{secretHeader}', which carries a secret or a signature.");
			}

			Dictionary<string, string> settings = new(StringComparer.OrdinalIgnoreCase) { ["Secret"] = hook.Secret };
			if (hook.PreviousSecret is { } previous)
			{
				settings["PreviousSecret"] = previous;
			}

			_hooks.Add(name, new WebhookHook(name, hook, scheme, new ConnectionDefinition { Name = name, Type = SECRET_TYPE, Settings = settings }));
		}
	}

	/// <summary>Gets the connection secrets; not <see langword="null"/> while a hook exists.</summary>
	public IConnectionSecrets? Secrets { get; }

	/// <summary>Finds a hook by the name of the route, compared without case.</summary>
	/// <param name="name">The name.</param>
	/// <param name="hook">The hook.</param>
	/// <returns><see langword="true"/> when there is such a hook.</returns>
	public bool TryGet(string name, [NotNullWhen(true)] out WebhookHook? hook) => _hooks.TryGetValue(name, out hook);

	private static Dictionary<string, IWorkflowWebhookSignatureScheme> BuildSchemes(IEnumerable<IWorkflowWebhookSignatureScheme> registered)
	{
		Dictionary<string, IWorkflowWebhookSignatureScheme> schemes = new(StringComparer.OrdinalIgnoreCase);
		foreach (IWorkflowWebhookSignatureScheme scheme in registered)
		{
			if (!schemes.TryAdd(scheme.Name, scheme))
			{
				throw new InvalidOperationException($"Two webhook signature schemes answer to the name '{scheme.Name}'.");
			}
		}

		foreach (IWorkflowWebhookSignatureScheme builtIn in (IWorkflowWebhookSignatureScheme[])
			[
				new GitHubWebhookSignatureScheme(),
				new SlackWebhookSignatureScheme(),
				new StripeWebhookSignatureScheme(),
				new StandardWebhooksSignatureScheme(),
				new HmacHeaderWebhookSignatureScheme(),
				new BearerWebhookSignatureScheme(),
				new BasicWebhookSignatureScheme(),
			])
		{
			_ = schemes.TryAdd(builtIn.Name, builtIn);
		}

		return schemes;
	}
}
