// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Internal;

/// <summary>The step methods and input types the schema cases read.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The types are only described: a schema is derived from a type, never from an instance.")]
public sealed partial class WorkflowStepSchemaTests
{
	private interface IOrderSteps
	{
		[Step(Name = "Orders/Ship", Version = "V2", Label = "Ship an order", Description = "Hands the parcel to the carrier.")]
		[SuppressMessage("Design", "CA1068:CancellationToken parameters must come last", Justification = "A step method may declare them anywhere, which is what is described here.")]
		Task<bool> ShipAsync(string orderId, StepRunContext context, int parcels, CancellationToken cancellationToken, bool express = false, string? note = null);

		[Step(Name = "Orders/Count", Version = "V1")]
		ValueTask<int> CountAsync(string orderId);

		[Step(Name = "Orders/Name", Version = "V1")]
		string Name(string orderId);

		[Step(Name = "Orders/Cancel", Version = "V1")]
		Task CancelAsync(string orderId);

		[Step(Name = "Orders/Archive", Version = "V1")]
		ValueTask ArchiveAsync(string orderId);

		[Step(Name = "Orders/Touch", Version = "V1")]
		void Touch(string orderId);

		[Step(Name = "Orders/Walk", Version = "V1")]
		Task<Node> WalkAsync(Node node);

		[Step(Name = "Orders/Clash", Version = "V1", ConnectionsMarked = true)]
		Task ClashAsync(Clash value);

		[Step(Name = "Orders/Explode", Version = "V1", ConnectionsMarked = true)]
		Task ExplodeAsync(Explosive value);

		[Step(Name = "Orders/Echo", Version = "V1")]
		Task<T> EchoAsync<T>(T value);

		[Step(Name = "Orders/Connect", Version = "V1", ConnectionsMarked = true)]
		Task<Login> ConnectAsync(
			[SecretValue] string token,
			[SecretValue] string[] keys,
			[ConnectionName] string connection,
			[ConnectionName("http")] string http,
			Login login,
			Endpoint[] targets,
			Dictionary<string, Login> logins,
			Bundle bundle,
			Positional positional,
			Node node);

		[Step(Name = "Orders/Login", Version = "V1")]
		Task LoginAsync(Login login);

		[Step(Name = "Orders/Hide", Version = "V1", ConnectionsMarked = true)]
		Task HideAsync(Hidden value);

		[Step(Name = "Orders/HideDeep", Version = "V1", ConnectionsMarked = true)]
		Task HideDeepAsync(Wrapper[] values);

		[Step(Name = "Orders/Seal", Version = "V1", ConnectionsMarked = true)]
		Task SealAsync(Sealed value);
	}

	private sealed record Login(string User, [property: SecretValue] string Password);

	private sealed record Endpoint([property: ConnectionName("smtp")] string Connection);

	private sealed record Bundle([property: SecretValue] string[] Tokens, [property: ConnectionName("sql")] List<string> Connections);

	private sealed record Positional([ConnectionName("http")] string Connection, [SecretValue] string Key);

	private sealed record Node([property: SecretValue] string Key, Node? Next);

	// Two members with one JSON name, which no schema can be built from.
	private sealed record Clash(string Name, [property: JsonPropertyName("name")] string Other);

	[JsonConverter(typeof(ExplosiveConverterFactory))]
	private sealed record Explosive(string Value);

	[JsonConverter(typeof(OpaqueConverter<Hidden>))]
	private sealed record Hidden([property: SecretValue] string Secret);

	private sealed record Wrapper(Hidden Inner);

	[JsonConverter(typeof(OpaqueConverter<Sealed>))]
	private sealed record Sealed(string Text);

	private sealed class ExplosiveConverterFactory : JsonConverterFactory
	{
		public override bool CanConvert(Type typeToConvert) => true;

		public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options)
			=> throw new TimeZoneNotFoundException("This converter cannot be created.");
	}

	private sealed class OpaqueConverter<T> : JsonConverter<T>
		where T : class
	{
		public override T? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => null;

		public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) => writer.WriteNullValue();
	}
}
