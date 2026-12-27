// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.Connections;
using GoldBull.OpsRotaPlus.Workflow.Internal;
using GoldBull.Workflow;
using GoldBull.Workflow.Engine;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// Tests the webhook steps and the sender that posts through a named connection, over fake connection services.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WebhookConnectionTests : IDisposable
{
	// The URL of the connection, which is a secret and must be in no failure.
	private const string Url = "https://hooks.example.com/services/T000/s3cr3t";
	private const string Name = "ops-hook";
	private const string StepName = "OpsRotaPlus/SendWebhookToConnection";

	private static readonly Guid Id = Guid.Parse("00000000-0000-0000-0000-000000000001");

	private readonly FakeConnections _connections = new();
	private readonly FakeResolver _resolver = new() { Name = Name };

	public static TheoryData<string> Operations => ["user", "group", "connection"];

	public void Dispose()
		=> _connections.Dispose();

	[Theory]
	[MemberData(nameof(Operations))]
	public async Task Send_PostsThePayloadOnceAsJsonToTheAddressOfTheConnection(string operation)
	{
		bool sent = await Run(Steps(), operation);

		Assert.True(sent);
		(HttpMethod method, Uri? address, string? type, string body) = Assert.Single(_connections.Requests);
		Assert.Equal(HttpMethod.Post, method);
		Assert.Equal(new Uri(Url), address);
		Assert.Equal("application/json", type);
		Assert.Equal("""{"state":"open"}""", body);

		// Both calls carry the step name, which is what the connection's step admission judges.
		Assert.Equal([(Name, StepName), (Name, StepName)], _connections.Asked);
	}

	[Theory]
	[InlineData("user")]
	[InlineData("group")]
	public async Task Send_NoConnectionName_AnswersNotSent(string operation)
	{
		_resolver.Name = null;

		Assert.False(await Run(Steps(), operation));
		Assert.Empty(_connections.Requests);
	}

	// A redirect is not a delivery either.
	[Theory]
	[InlineData(HttpStatusCode.Found)]
	[InlineData(HttpStatusCode.InternalServerError)]
	public async Task Send_StatusOutside2xx_FailsWithTheStatus(HttpStatusCode status)
	{
		_connections.Status = status;

		string message = await Failure("connection");

		Assert.Contains($"status {(int)status}", message, StringComparison.Ordinal);
		Assert.Contains(Name, message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task Send_UnknownConnection_FailsWithItsNameAndReason()
	{
		_connections.Known = false;

		string message = await Failure("connection");

		Assert.Contains(Name, message, StringComparison.Ordinal);
		Assert.Contains(nameof(ConnectionFailureReason.UnknownConnection), message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task Send_StepNotAdmitted_FailsWithTheReason()
	{
		_connections.AllowedSteps = ["Other/*"];

		string message = await Failure("connection");

		Assert.Contains(nameof(ConnectionFailureReason.StepNotAllowed), message, StringComparison.Ordinal);
		Assert.Empty(_connections.Requests);
	}

	[Fact]
	public async Task Send_ConnectionOfAnotherType_IsRefused()
	{
		_connections.Type = "http";

		string message = await Failure("connection");

		Assert.Contains(nameof(ConnectionFailureReason.RequestRefused), message, StringComparison.Ordinal);
		Assert.Empty(_connections.Requests);
	}

	[Theory]
	[MemberData(nameof(Operations))]
	public async Task Send_ClientQuotesTheUrl_FailsWithoutIt(string operation)
	{
		_connections.Failure = new HttpRequestException($"No route to {Url}", new InvalidOperationException(Url));

		string message = await Failure(operation);

		Assert.Contains(Name, message, StringComparison.Ordinal);
	}

	// A caller can pass a URL where a name belongs; it must not be repeated.
	[Fact]
	public async Task SendWebhookToConnection_UrlAsName_FailsWithoutQuotingIt()
	{
		NotificationFailedException exception = await Assert.ThrowsAsync<NotificationFailedException>(
			() => Steps().SendWebhookToConnectionAsync(Url, "{}", Context(), TestContext.Current.CancellationToken));

		Assert.DoesNotContain(Url, exception.ToString(), StringComparison.Ordinal);
		Assert.Empty(_connections.Asked);
	}

	// A host without webhooks need not register connections, so their absence only shows when a webhook step runs.
	[Fact]
	public async Task Send_NoConnectionServices_FailsNamingTheChannel()
	{
		OpsRotaPlusChannelSteps steps = Steps(new ServiceCollection().BuildServiceProvider());

		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(() => Run(steps, "connection"));

		Assert.Contains(" Webhook ", exception.Message, StringComparison.Ordinal);
	}

	private async Task<string> Failure(string operation)
	{
		NotificationFailedException exception = await Assert.ThrowsAsync<NotificationFailedException>(() => Run(Steps(), operation)).ConfigureAwait(false);

		Assert.Null(exception.InnerException);
		Assert.DoesNotContain(Url, exception.ToString(), StringComparison.Ordinal);
		return exception.Message;
	}

	private static StepRunContext Context()
		=> new() { Instance = new WorkflowInstanceId { InstanceId = "instance-1" }, StepName = StepName };

	private static async Task<bool> Run(OpsRotaPlusChannelSteps steps, string operation)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		const string PAYLOAD = """{"state":"open"}""";

		return operation switch
		{
			"user" => await steps.SendWebhookToUserAsync(Id, PAYLOAD, Context(), cancellationToken).ConfigureAwait(false),
			"group" => await steps.SendWebhookToGroupAsync(Id, PAYLOAD, Context(), cancellationToken).ConfigureAwait(false),
			_ => await steps.SendWebhookToConnectionAsync(Name, PAYLOAD, Context(), cancellationToken).ConfigureAwait(false),
		};
	}

	private OpsRotaPlusChannelSteps Steps()
		=> Steps(new ServiceCollection()
			.AddKeyedSingleton<IConnectionSource>("hooks", _connections)
			.AddKeyedSingleton<IConnectionHttpClientProvider>("hooks", _connections)
			.BuildServiceProvider());

	private OpsRotaPlusChannelSteps Steps(IServiceProvider provider)
	{
		IOptions<OpsRotaPlusStepsOptions> options = Options.Create(new OpsRotaPlusStepsOptions { WebhookServiceKey = "hooks" });
		return new(provider, _resolver, new WebhookConnectionSender(provider, options), options);
	}

	private sealed class FakeResolver : IOpsRotaPlusContactResolver
	{
		public string? Name { get; set; }

		public Task<string?> ResolveUserAddressAsync(Guid userId, NotificationType channel, CancellationToken cancellationToken = default)
			=> Task.FromResult(Name);

		public Task<string?> ResolveGroupAddressAsync(Guid groupId, NotificationType channel, CancellationToken cancellationToken = default)
			=> Task.FromResult(Name);
	}

	internal sealed class FakeConnections : HttpMessageHandler, IConnectionSource, IConnectionHttpClientProvider
	{
		public bool Known { get; set; } = true;

		public string Type { get; set; } = "opsrotaplus-webhook";

		public IReadOnlyList<string> AllowedSteps { get; set; } = [];

		public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

		public Exception? Failure { get; set; }

		public List<(string Name, string? StepName)> Asked { get; } = [];

		public List<(HttpMethod Method, Uri? Address, string? Type, string Body)> Requests { get; } = [];

		public ValueTask<ConnectionDefinition?> GetAsync(string name, CancellationToken cancellationToken)
		{
			Asked.Add((name, StepName));
			return ValueTask.FromResult<ConnectionDefinition?>(Known ? new ConnectionDefinition { Name = name, Type = Type, AllowedSteps = AllowedSteps } : null);
		}

		public ValueTask<HttpClient> GetClientAsync(string connectionName, string? stepName, CancellationToken cancellationToken)
		{
			Asked.Add((connectionName, stepName));

#pragma warning disable CA2000 // The provider owns the client, as the real one does.
			return ValueTask.FromResult(new HttpClient(this, disposeHandler: false) { BaseAddress = new Uri(Url) });
#pragma warning restore CA2000
		}

		protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			if (Failure is not null)
			{
				throw Failure;
			}

			string body = await request.Content!.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
			Requests.Add((request.Method, request.RequestUri, request.Content.Headers.ContentType?.MediaType, body));
			return new HttpResponseMessage(Status);
		}
	}
}
