// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Connections;
using GoldBull.Workflow.Api.Webhooks;

using Microsoft.Extensions.Configuration;

namespace GoldBull.Workflow.Api;

/// <summary>
/// The startup rules of webhooks: an invalid hook stops the host, so nothing is served that could start workflows without a
/// verified sender or copy a credential into history. The expectations come from the documented rules of each setting of
/// <see cref="WorkflowWebhookOptions"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WebhookSchemeConfigurationTests
{
	private static WorkflowWebhookOptions Valid() => new()
	{
		TaskHub = "default",
		Scheme = "GitHub",
		Secret = "secret:env:HOOK_SECRET",
		WorkflowName = "Order",
	};

	private static WorkflowApiOptions Options(string name, WorkflowWebhookOptions hook) => new()
	{
		TaskHubs = new Dictionary<string, TaskHubOptions>(StringComparer.OrdinalIgnoreCase) { ["default"] = new() },
		Webhooks = new Dictionary<string, WorkflowWebhookOptions>(StringComparer.OrdinalIgnoreCase) { [name] = hook },
	};

	/// <summary>Every change to a valid hook that must stop the host, by name.</summary>
	public static TheoryData<string> InvalidChanges =>
	[
		"unknown task hub", "no scheme", "literal secret", "literal previous secret", "secret without reference", "no workflow", "event relay", "entity call",
		"start with instance id", "start with event name", "raise without instance id", "raise without event name", "bad filter",
		"bad input", "no tolerance", "tolerance above an hour", "no body", "body above the hard limit", "no attempts", "too many attempts", "zero window",
		"basic without user", "basic user with a colon", "hmac without settings", "hmac without header", "hmac without body",
		"hmac with two bodies", "hmac with unknown placeholder", "hmac signs no timestamp header", "hmac timestamp without header",
		"authorization header", "proxy authorization header", "cookie header", "signature header of hmac", "fairness key too long",
	];

	private static void Apply(string change, WorkflowWebhookOptions hook)
	{
		WorkflowWebhookHmacOptions Hmac(string signedContent = "{body}", string? timestampHeader = null)
		{
			hook.Scheme = "HmacHeader";
			return hook.Hmac = new WorkflowWebhookHmacOptions { Header = "X-Signature", SignedContent = signedContent, TimestampHeader = timestampHeader };
		}

		void Raise()
		{
			hook.Action = WorkflowWebhookAction.RaiseEvent;
			hook.EventName = "go";
			hook.InstanceIdExpression = "Body.id";
		}

		switch (change)
		{
			case "unknown task hub": hook.TaskHub = "other"; break;
			case "no scheme": hook.Scheme = " "; break;
			case "literal secret": hook.Secret = "hunter2"; break;
			case "literal previous secret": hook.PreviousSecret = "hunter2"; break;
			case "secret without reference": hook.Secret = "secret:env"; break;
			case "no workflow": hook.WorkflowName = string.Empty; break;
			case "event relay": hook.WorkflowName = "Workflow/EventRelay"; break;
			case "entity call": hook.WorkflowName = "Workflow/EntityCall"; break;
			case "start with instance id": hook.InstanceIdExpression = "Body.id"; break;
			case "start with event name": hook.EventName = "go"; break;
			case "raise without instance id": Raise(); hook.InstanceIdExpression = null; break;
			case "raise without event name": Raise(); hook.EventName = null; break;
			case "bad filter": hook.Filter = "Body."; break;
			case "bad input": hook.Input = "["; break;
			case "no tolerance": hook.Tolerance = TimeSpan.Zero; break;
			case "tolerance above an hour": hook.Tolerance = new TimeSpan(1, 0, 1); break;
			case "no body": hook.MaxBodyBytes = 0; break;
			case "body above the hard limit": hook.MaxBodyBytes = WorkflowWebhookOptions.HARD_MAX_BODY_BYTES + 1; break;
			case "no attempts": hook.MaxStartAttempts = 0; break;
			case "too many attempts": hook.MaxStartAttempts = 11; break;
			case "zero window": hook.DeduplicationWindow = TimeSpan.Zero; break;
			case "basic without user": hook.Scheme = "Basic"; break;
			case "basic user with a colon": hook.Scheme = "basic"; hook.UserName = "a:b"; break;
			case "hmac without settings": hook.Scheme = "HmacHeader"; break;
			case "hmac without header": Hmac().Header = string.Empty; break;
			case "hmac without body": _ = Hmac("{timestamp}", "X-Timestamp"); break;
			case "hmac with two bodies": _ = Hmac("{body}{body}"); break;
			case "hmac with unknown placeholder": _ = Hmac("{id}.{body}"); break;
			case "hmac signs no timestamp header": _ = Hmac("{body}", "X-Timestamp"); break;
			case "hmac timestamp without header": _ = Hmac("{timestamp}:{body}"); break;
			case "authorization header": hook.AllowedHeaders = ["authorization"]; break;
			case "proxy authorization header": hook.AllowedHeaders = ["Proxy-Authorization"]; break;
			case "cookie header": hook.AllowedHeaders = ["COOKIE"]; break;
			case "fairness key too long": hook.FairnessKey = new string('k', 201); break;
			case "signature header of hmac": _ = Hmac(); hook.AllowedHeaders = ["x-signature"]; break;
			default: throw new ArgumentOutOfRangeException(nameof(change), change, "No such change.");
		}
	}

	/// <summary>Every invalid change stops the host when the API is added, and the message names the hook.</summary>
	/// <param name="change">The change to a valid hook.</param>
	[Theory]
	[MemberData(nameof(InvalidChanges))]
	public void InvalidHook_StopsTheHost(string change)
	{
		WorkflowWebhookOptions hook = Valid();
		Apply(change, hook);

		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => WebhookOptionsValidator.Validate(Options("ci", hook)));

		Assert.Contains("WorkflowApi:Webhooks:ci", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("hunter2", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>The valid hook, and one of each optional form, passes.</summary>
	[Fact]
	public void ValidHooks_Pass()
	{
		WebhookOptionsValidator.Validate(Options("ci", Valid()));

		WorkflowWebhookOptions raise = Valid();
		raise.Tolerance = TimeSpan.FromHours(1);
		raise.Action = WorkflowWebhookAction.RaiseEvent;
		raise.EventName = "go";
		raise.InstanceIdExpression = "Body.id";
		raise.Scheme = "HmacHeader";
		raise.Hmac = new WorkflowWebhookHmacOptions { Header = "X-Signature", SignedContent = "v1:{timestamp}:{body}", TimestampHeader = "X-Timestamp" };
		raise.AllowedHeaders = ["X-Timestamp"];
		WebhookOptionsValidator.Validate(Options("grafana.alerts_1-a", raise));
	}

	/// <summary>A name that a connection could not have is refused, since it names the secret definition and part of the instance id.</summary>
	/// <param name="name">The hook name.</param>
	[Theory]
	[InlineData("")]
	[InlineData("a b")]
	[InlineData("a/b")]
	[InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
	public void InvalidName_StopsTheHost(string name)
		=> Assert.Throws<InvalidOperationException>(() => WebhookOptionsValidator.Validate(Options(name, Valid())));

	/// <summary>A scheme nobody provides stops the host.</summary>
	[Fact]
	public void UnknownScheme_StopsTheHost()
	{
		WorkflowWebhookOptions hook = Valid();
		hook.Scheme = "Nope";

		Assert.Throws<InvalidOperationException>(() => new WebhookHooks(Options("ci", hook), [], new StubSecrets()));
	}

	/// <summary>A host with hooks and no connection services stops, and one with no hooks does not need them.</summary>
	[Fact]
	public void HooksWithoutConnectionSecrets_StopTheHost()
	{
		Assert.Throws<InvalidOperationException>(() => new WebhookHooks(Options("ci", Valid()), []));
		_ = new WebhookHooks(new WorkflowApiOptions(), []);
	}

	/// <summary>The header that carries the signature of a built-in scheme, or one a host scheme declares, is refused.</summary>
	/// <param name="scheme">The scheme.</param>
	/// <param name="header">The header named in the allow list.</param>
	[Theory]
	[InlineData("GitHub", "x-hub-signature-256")]
	[InlineData("Slack", "X-Slack-Signature")]
	[InlineData("Stripe", "Stripe-Signature")]
	[InlineData("StandardWebhooks", "Webhook-Signature")]
	[InlineData("Custom", "X-Custom-Token")]
	public void SecretHeaderOfTheScheme_StopsTheHost(string scheme, string header)
	{
		WorkflowWebhookOptions hook = Valid();
		hook.Scheme = scheme;
		hook.AllowedHeaders = [header];

		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
			() => new WebhookHooks(Options("ci", hook), [new CustomScheme()], new StubSecrets()));

		Assert.Contains("AllowedHeaders", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>The hooks bind from configuration, every setting included.</summary>
	[Fact]
	public void Hooks_BindFromConfiguration()
	{
		IConfigurationRoot configuration = new ConfigurationBuilder()
			.AddInMemoryCollection(new Dictionary<string, string?>
			{
				["WorkflowApi:Webhooks:ci:TaskHub"] = "default",
				["WorkflowApi:Webhooks:ci:Scheme"] = "HmacHeader",
				["WorkflowApi:Webhooks:ci:Secret"] = "secret:env:A",
				["WorkflowApi:Webhooks:ci:PreviousSecret"] = "secret:env:B",
				["WorkflowApi:Webhooks:ci:Action"] = "RaiseEvent",
				["WorkflowApi:Webhooks:ci:Tolerance"] = "00:01:00",
				["WorkflowApi:Webhooks:ci:DeduplicationWindow"] = "01:00:00",
				["WorkflowApi:Webhooks:ci:AllowedHeaders:0"] = "X-One",
				["WorkflowApi:Webhooks:ci:Hmac:Header"] = "X-Signature",
				["WorkflowApi:Webhooks:ci:Hmac:Encoding"] = "Base64",
			})
			.Build();

		WorkflowWebhookOptions hook = configuration.GetSection(WorkflowApiOptions.SECTION_NAME).Get<WorkflowApiOptions>()!.Webhooks["ci"];

		Assert.Equal(("default", "HmacHeader", "secret:env:A", "secret:env:B"), (hook.TaskHub, hook.Scheme, hook.Secret, hook.PreviousSecret));
		Assert.Equal((WorkflowWebhookAction.RaiseEvent, TimeSpan.FromMinutes(1), TimeSpan.FromHours(1)), (hook.Action, hook.Tolerance, hook.DeduplicationWindow));
		Assert.Equal(["X-One"], hook.AllowedHeaders);
		Assert.Equal(("X-Signature", WorkflowWebhookHmacEncoding.Base64), (hook.Hmac!.Header, hook.Hmac.Encoding));
	}

	private sealed class CustomScheme : IWorkflowWebhookSignatureScheme
	{
		public string Name => "Custom";

		public IReadOnlyList<string> SecretHeaders => ["X-Custom-Token"];

		public WorkflowWebhookVerification Verify(WorkflowWebhookRequest request) => WorkflowWebhookVerification.Refused;
	}

	private sealed class StubSecrets : IConnectionSecrets
	{
		public ValueTask<string?> ReadAsync(ConnectionDefinition connection, string key, CancellationToken cancellationToken) => ValueTask.FromResult<string?>(null);

		public ValueTask<IReadOnlyList<string>> ReadRotatingAsync(ConnectionDefinition connection, string key, CancellationToken cancellationToken)
			=> ValueTask.FromResult<IReadOnlyList<string>>([]);
	}
}
