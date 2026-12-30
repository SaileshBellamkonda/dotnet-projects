// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GoldBull.Workflow.Steps.Entra.Internal;

/// <content>The users.</content>
internal sealed partial class EntraSteps
{
	private const string SELECT = "id,userPrincipalName,displayName,givenName,surname,mail,jobTitle,department,accountEnabled";

	// A link to a next page is followed this often at the most
	private const int MAX_PAGES = 50;

	private const int MAX_VALUE_LENGTH = 1024;

	private const string GUEST_MARK = "#EXT#";

	// Passwords, sign-in names and identities, the account state and what the directory owns: written by no list
	private static readonly HashSet<string> _neverWritten = new(StringComparer.OrdinalIgnoreCase)
	{
		"passwordProfile", "passwordPolicies", "userPrincipalName", "accountEnabled", "identities", "userType", "id", "authorizationInfo",
		"onPremisesImmutableId",
	};

	private void RequireDomains()
	{
		if (options.AllowedUserDomains.Count == 0)
		{
			throw Refuse("Nothing is allowed until EntraStepOptions.AllowedUserDomains lists a domain.");
		}
	}

	private void RequireWrite(string operation)
	{
		if (!options.AllowedWriteOperations.Contains(operation, StringComparer.OrdinalIgnoreCase))
		{
			throw Refuse($"The step needs '{operation}' in EntraStepOptions.AllowedWriteOperations.");
		}
	}

	private bool InAllowedDomain(string? name)
		=> name is not null && PrincipalName().IsMatch(name)
			&& (options.AllowGuests || !name.Contains(GUEST_MARK, StringComparison.OrdinalIgnoreCase))
			&& options.AllowedUserDomains.Contains(name[(name.IndexOf('@', StringComparison.Ordinal) + 1)..], StringComparer.OrdinalIgnoreCase);

	// An object id is judged by the name of the user it leads to; a name is judged here as well
	private void CheckUser(string? user)
	{
		RequireDomains();
		if (!Guid.TryParseExact(user, "D", out _) && !InAllowedDomain(user))
		{
			throw Refuse("The user is no object id and no principal name of AllowedUserDomains; guests need AllowGuests.");
		}
	}

	private async Task<EntraGraph> ConnectAsync(string step, string name, StepRunContext? context, CancellationToken cancellationToken)
	{
		ConnectionDefinition connection = await connections.GetForStepAsync(name, context?.StepName, cancellationToken).ConfigureAwait(false);
		if (!string.Equals(connection.Type, CONNECTION_TYPE, StringComparison.OrdinalIgnoreCase))
		{
			throw Refuse($"The connection '{connection.Name}' is not of the type '{CONNECTION_TYPE}'.");
		}

		HttpClient client = await clients.GetClientAsync(connection.Name, context?.StepName, cancellationToken).ConfigureAwait(false);
		return new EntraGraph(step, connection, client, redactor);
	}

	// The user with the named properties beside the usual ones, or null. A user of another domain is refused without a word about them.
	private async Task<(JsonElement User, IConnectionRedaction Redaction)?> ReadUserAsync(
		EntraGraph graph, string user, IEnumerable<string> more, CancellationToken cancellationToken)
	{
		string select = string.Join(',', SELECT.Split(',').Concat(more).Distinct(StringComparer.OrdinalIgnoreCase));
		EntraAnswer answer = await graph
			.SendAsync(HttpMethod.Get, $"users/{Uri.EscapeDataString(user)}?$select={select}", body: null, cancellationToken)
			.ConfigureAwait(false);
		if (answer.Status == HttpStatusCode.NotFound)
		{
			return null;
		}

		if (!answer.Succeeded)
		{
			throw graph.Failure(answer);
		}

		JsonElement read = graph.Object(answer);
		return InAllowedDomain(Text(read, "userPrincipalName")) && Guid.TryParseExact(Text(read, "id"), "D", out _)
			? (read, answer.Redaction)
			: throw Refuse("The user is not in AllowedUserDomains, or is a guest and AllowGuests is off.");
	}

	private async Task<(JsonElement User, string Id)> RequireUserAsync(
		EntraGraph graph, string user, IEnumerable<string> more, CancellationToken cancellationToken)
	{
		(JsonElement read, _) = await ReadUserAsync(graph, user, more, cancellationToken).ConfigureAwait(false)
			?? throw Refuse("The user does not exist.");
		return (read, Text(read, "id")!);
	}

	private static string? Text(JsonElement element, string name)
		=> element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
			? value.GetString()
			: null;

	private static EntraUserV1 Convert(JsonElement user, IConnectionRedaction redaction)
	{
		string? Clean(string name) => Text(user, name) is { } text ? redaction.Redact(text) : null;
		bool? enabled = user.TryGetProperty("accountEnabled", out JsonElement value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False
			? value.GetBoolean()
			: null;
		return new EntraUserV1(
			Clean("id")!, Clean("userPrincipalName")!, Clean("displayName"), Clean("givenName"), Clean("surname"), Clean("mail"),
			Clean("jobTitle"), Clean("department"), enabled);
	}

	private async Task<EntraUserResultV1> GetUserAsync(EntraUserRequestV1 request, StepRunContext? context, CancellationToken cancellationToken)
	{
		CheckUser(request.User);
		EntraGraph graph = await ConnectAsync("Entra/GetUser", request.Connection, context, cancellationToken).ConfigureAwait(false);
		return await ReadUserAsync(graph, request.User, [], cancellationToken).ConfigureAwait(false) is { } read
			? new EntraUserResultV1(true, Convert(read.User, read.Redaction))
			: new EntraUserResultV1(false, null);
	}

	private async Task<EntraFindUsersResultV1> FindUsersAsync(EntraFindUsersRequestV1 request, StepRunContext? context, CancellationToken cancellationToken)
	{
		RequireDomains();
		if (!Enum.IsDefined(request.Property) || string.IsNullOrEmpty(request.Value) || request.Value.Length > 256 || request.Value.Any(char.IsControl))
		{
			throw Refuse("The search needs a property and a value of up to 256 characters without control characters.");
		}

		string property = request.Property.ToString();
		property = char.ToLowerInvariant(property[0]) + property[1..];
		// A quote is doubled in a string of OData
		string value = request.Value.Replace("'", "''", StringComparison.Ordinal);
		string filter = request.StartsWith ? $"startswith({property},'{value}')" : $"{property} eq '{value}'";
		string? path = string.Create(
			CultureInfo.InvariantCulture, $"users?$filter={Uri.EscapeDataString(filter)}&$select={SELECT}&$top={Math.Min(options.MaxResults + 1, 999)}");

		EntraGraph graph = await ConnectAsync("Entra/FindUsers", request.Connection, context, cancellationToken).ConfigureAwait(false);
		List<EntraUserV1> users = [];
		for (int page = 0; path is not null; page++)
		{
			if (page == MAX_PAGES)
			{
				return new EntraFindUsersResultV1(users, true);
			}

			EntraAnswer answer = await graph.SendAsync(HttpMethod.Get, path, body: null, cancellationToken).ConfigureAwait(false);
			if (!answer.Succeeded)
			{
				throw graph.Failure(answer);
			}

			JsonElement reply = graph.Object(answer);
			foreach (JsonElement user in Values(reply))
			{
				if (!InAllowedDomain(Text(user, "userPrincipalName")))
				{
					continue;
				}

				if (users.Count == options.MaxResults)
				{
					return new EntraFindUsersResultV1(users, true);
				}

				users.Add(Convert(user, answer.Redaction));
			}

			path = Text(reply, "@odata.nextLink") is { } link ? graph.NextPath(link) : null;
		}

		return new EntraFindUsersResultV1(users, false);
	}

	private static JsonElement.ArrayEnumerator Values(JsonElement reply)
		=> reply.TryGetProperty("value", out JsonElement values) && values.ValueKind == JsonValueKind.Array
			? values.EnumerateArray()
			: throw Refuse("Microsoft Graph sent no list.");

	private Dictionary<string, JsonElement> CheckProperties(IReadOnlyDictionary<string, JsonElement> properties)
	{
		Dictionary<string, JsonElement> checkedProperties = new(StringComparer.OrdinalIgnoreCase);
		foreach ((string name, JsonElement value) in properties)
		{
			// The name is not quoted: it could hold a value
			if (name is null || !PropertyName().IsMatch(name) || _neverWritten.Contains(name)
				|| !options.WritableProperties.Contains(name, StringComparer.OrdinalIgnoreCase))
			{
				throw Refuse("A property of the request is not in WritableProperties, or is never written.");
			}

			if (!IsPlain(value) || !checkedProperties.TryAdd(name, value))
			{
				throw Refuse("A property value is a text, a number, true, false, null or a list of texts, and is named once.");
			}
		}

		return checkedProperties;

		static bool IsPlain(JsonElement value) => value.ValueKind switch
		{
			JsonValueKind.String => value.GetString()!.Length <= MAX_VALUE_LENGTH,
			JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False or JsonValueKind.Null => true,
			JsonValueKind.Array => value.GetArrayLength() <= 100
				&& value.EnumerateArray().All(static item => item.ValueKind == JsonValueKind.String && item.GetString()!.Length <= MAX_VALUE_LENGTH),
			_ => false,
		};
	}

	private static bool Holds(JsonElement user, Dictionary<string, JsonElement> wanted)
		=> wanted.All(pair => user.TryGetProperty(pair.Key, out JsonElement held)
			? JsonElement.DeepEquals(held, pair.Value)
			: pair.Value.ValueKind == JsonValueKind.Null);

	private static byte[] Json(Action<Utf8JsonWriter> write)
	{
		ArrayBufferWriter<byte> buffer = new();
		using (Utf8JsonWriter writer = new(buffer))
		{
			writer.WriteStartObject();
			write(writer);
			writer.WriteEndObject();
		}

		return buffer.WrittenSpan.ToArray();
	}

	private static void Write(Utf8JsonWriter writer, Dictionary<string, JsonElement> properties)
	{
		foreach ((string name, JsonElement value) in properties)
		{
			writer.WritePropertyName(name);
			value.WriteTo(writer);
		}
	}

	// Long, random and of all four kinds, so that every password rule takes it. Nobody is ever told: the user resets it.
	private static string NewPassword()
	{
		char[] password =
		[
			.. RandomNumberGenerator.GetString("ABCDEFGHJKLMNPQRSTUVWXYZ", 8),
			.. RandomNumberGenerator.GetString("abcdefghijkmnopqrstuvwxyz", 12),
			.. RandomNumberGenerator.GetString("23456789", 8),
			.. RandomNumberGenerator.GetString("!#%*-_=?", 4),
		];
		RandomNumberGenerator.Shuffle(password.AsSpan());
		return new string(password);
	}

	private async Task<EntraWriteResultV1> CreateUserAsync(EntraCreateUserRequestV1 request, StepRunContext? context, CancellationToken cancellationToken)
	{
		RequireWrite("CreateUser");
		RequireDomains();
		if (!InAllowedDomain(request.UserPrincipalName))
		{
			throw Refuse("The principal name is not one of AllowedUserDomains; guests need AllowGuests.");
		}

		if (string.IsNullOrWhiteSpace(request.DisplayName) || request.DisplayName.Length > 256
			|| request.MailNickname is null || !Nickname().IsMatch(request.MailNickname))
		{
			throw Refuse("The user needs a display name and a mail nickname without spaces and '@'.");
		}

		Dictionary<string, JsonElement> properties = CheckProperties(request.Properties ?? new Dictionary<string, JsonElement>());
		if (properties.ContainsKey("displayName") || properties.ContainsKey("mailNickname"))
		{
			throw Refuse("DisplayName and MailNickname are parameters of their own.");
		}

		EntraGraph graph = await ConnectAsync("Entra/CreateUser", request.Connection, context, cancellationToken).ConfigureAwait(false);
		string[] more = ["mailNickname", .. properties.Keys];
		Dictionary<string, JsonElement> wanted = new(properties, StringComparer.OrdinalIgnoreCase)
		{
			["displayName"] = Element(writer => writer.WriteStringValue(request.DisplayName)),
			["mailNickname"] = Element(writer => writer.WriteStringValue(request.MailNickname)),
			["accountEnabled"] = Element(writer => writer.WriteBooleanValue(request.AccountEnabled)),
		};

		EntraWriteResultV1 Existing((JsonElement User, IConnectionRedaction Redaction) read)
			=> Holds(read.User, wanted)
				? new EntraWriteResultV1(read.Redaction.Redact(Text(read.User, "id")!), false)
				: throw Refuse("A user of this principal name exists with other values.");

		if (await ReadUserAsync(graph, request.UserPrincipalName, more, cancellationToken).ConfigureAwait(false) is { } present)
		{
			return Existing(present);
		}

		string password = NewPassword();
		byte[] body = Json(writer =>
		{
			writer.WriteString("userPrincipalName", request.UserPrincipalName);
			writer.WriteString("displayName", request.DisplayName);
			writer.WriteString("mailNickname", request.MailNickname);
			writer.WriteBoolean("accountEnabled", request.AccountEnabled);
			writer.WriteStartObject("passwordProfile");
			writer.WriteBoolean("forceChangePasswordNextSignIn", true);
			writer.WriteString("password", password);
			writer.WriteEndObject();
			Write(writer, properties);
		});
		EntraAnswer answer = await graph.SendAsync(HttpMethod.Post, "users", body, cancellationToken).ConfigureAwait(false);
		if (answer.Succeeded)
		{
			return new EntraWriteResultV1(answer.Redaction.Redact(Text(graph.Object(answer), "id") ?? string.Empty), true);
		}

		// Another call can have created the user in between
		return await ReadUserAsync(graph, request.UserPrincipalName, more, cancellationToken).ConfigureAwait(false) is { } created
			? Existing(created)
			: throw graph.Failure(answer, password);
	}

	private static JsonElement Element(Action<Utf8JsonWriter> write)
	{
		ArrayBufferWriter<byte> buffer = new();
		using (Utf8JsonWriter writer = new(buffer))
		{
			write(writer);
		}

		using JsonDocument document = JsonDocument.Parse(buffer.WrittenMemory);
		return document.RootElement.Clone();
	}

	private async Task<EntraWriteResultV1> UpdateUserAsync(EntraUpdateUserRequestV1 request, StepRunContext? context, CancellationToken cancellationToken)
	{
		RequireWrite("UpdateUser");
		CheckUser(request.User);
		if (request.Properties is not { Count: > 0 })
		{
			throw Refuse("The request names no property.");
		}

		Dictionary<string, JsonElement> properties = CheckProperties(request.Properties);
		EntraGraph graph = await ConnectAsync("Entra/UpdateUser", request.Connection, context, cancellationToken).ConfigureAwait(false);
		(JsonElement user, string id) = await RequireUserAsync(graph, request.User, properties.Keys, cancellationToken).ConfigureAwait(false);
		return await PatchAsync(graph, user, id, properties, cancellationToken).ConfigureAwait(false);
	}

	private async Task<EntraWriteResultV1> SetAccountEnabledAsync(
		EntraSetAccountEnabledRequestV1 request, StepRunContext? context, CancellationToken cancellationToken)
	{
		RequireWrite("SetAccountEnabled");
		CheckUser(request.User);
		EntraGraph graph = await ConnectAsync("Entra/SetAccountEnabled", request.Connection, context, cancellationToken).ConfigureAwait(false);
		(JsonElement user, string id) = await RequireUserAsync(graph, request.User, [], cancellationToken).ConfigureAwait(false);
		Dictionary<string, JsonElement> wanted = new(StringComparer.OrdinalIgnoreCase)
		{
			["accountEnabled"] = Element(writer => writer.WriteBooleanValue(request.Enabled)),
		};
		return await PatchAsync(graph, user, id, wanted, cancellationToken).ConfigureAwait(false);
	}

	private static async Task<EntraWriteResultV1> PatchAsync(
		EntraGraph graph, JsonElement user, string id, Dictionary<string, JsonElement> wanted, CancellationToken cancellationToken)
	{
		if (Holds(user, wanted))
		{
			return new EntraWriteResultV1(id, false);
		}

		EntraAnswer answer = await graph
			.SendAsync(HttpMethod.Patch, $"users/{id}", Json(writer => Write(writer, wanted)), cancellationToken)
			.ConfigureAwait(false);
		return answer.Succeeded ? new EntraWriteResultV1(id, true) : throw graph.Failure(answer);
	}

	private async Task<EntraWriteResultV1> ChangeMemberAsync(
		string operation, EntraGroupMemberRequestV1 request, bool add, StepRunContext? context, CancellationToken cancellationToken)
	{
		RequireWrite(operation);
		CheckUser(request.User);
		if (!Guid.TryParseExact(request.GroupId, "D", out Guid group)
			|| !options.AllowedGroupIds.Any(allowed => Guid.TryParseExact(allowed, "D", out Guid listed) && listed == group))
		{
			throw Refuse("The group is not in AllowedGroupIds.");
		}

		EntraGraph graph = await ConnectAsync("Entra/" + operation, request.Connection, context, cancellationToken).ConfigureAwait(false);
		(_, string id) = await RequireUserAsync(graph, request.User, [], cancellationToken).ConfigureAwait(false);
		EntraAnswer answer = add
			? await graph.SendAsync(
				HttpMethod.Post,
				$"groups/{group:D}/members/$ref",
				Json(writer => writer.WriteString("@odata.id", $"{graph.Base}directoryObjects/{id}")),
				cancellationToken).ConfigureAwait(false)
			: await graph.SendAsync(HttpMethod.Delete, $"groups/{group:D}/members/{id}/$ref", body: null, cancellationToken).ConfigureAwait(false);
		if (answer.Succeeded)
		{
			return new EntraWriteResultV1(id, true);
		}

		// A membership that the application may not see looks like none, so only "not found" says there is nothing to remove
		if (!add && answer.Status != HttpStatusCode.NotFound)
		{
			throw graph.Failure(answer);
		}

		// The wording of an error is not relied on: the membership itself is asked
		return await IsMemberAsync(graph, id, group, cancellationToken).ConfigureAwait(false) == add
			? new EntraWriteResultV1(id, false)
			: throw graph.Failure(answer);
	}

	private static async Task<bool> IsMemberAsync(EntraGraph graph, string id, Guid group, CancellationToken cancellationToken)
	{
		string? path = $"users/{id}/memberOf?$select=id&$top=999";
		for (int page = 0; path is not null && page < MAX_PAGES; page++)
		{
			EntraAnswer answer = await graph.SendAsync(HttpMethod.Get, path, body: null, cancellationToken).ConfigureAwait(false);
			if (!answer.Succeeded)
			{
				throw graph.Failure(answer);
			}

			JsonElement reply = graph.Object(answer);
			if (Values(reply).Any(entry => Guid.TryParse(Text(entry, "id"), out Guid held) && held == group))
			{
				return true;
			}

			path = Text(reply, "@odata.nextLink") is { } link ? graph.NextPath(link) : null;
		}

		// Not to have seen all of them is not to know that the group is not among them
		return path is null ? false : throw Refuse("The user is a member of too many groups to tell whether this one is among them.");
	}

	private async Task<EntraWriteResultV1> RevokeAsync(EntraUserRequestV1 request, StepRunContext? context, CancellationToken cancellationToken)
	{
		RequireWrite("RevokeSignInSessions");
		CheckUser(request.User);
		EntraGraph graph = await ConnectAsync("Entra/RevokeSignInSessions", request.Connection, context, cancellationToken).ConfigureAwait(false);
		(_, string id) = await RequireUserAsync(graph, request.User, [], cancellationToken).ConfigureAwait(false);
		EntraAnswer answer = await graph.SendAsync(HttpMethod.Post, $"users/{id}/revokeSignInSessions", body: null, cancellationToken).ConfigureAwait(false);
		return answer.Succeeded ? new EntraWriteResultV1(id, true) : throw graph.Failure(answer);
	}

	[GeneratedRegex(@"^[A-Za-z0-9_][A-Za-z0-9._'#!^~+-]*@[A-Za-z0-9-]+(\.[A-Za-z0-9-]+)+\z", RegexOptions.CultureInvariant)]
	private static partial Regex PrincipalName();

	[GeneratedRegex(@"^[A-Za-z][A-Za-z0-9]*\z", RegexOptions.CultureInvariant)]
	private static partial Regex PropertyName();

	[GeneratedRegex(@"^[A-Za-z0-9._'#!^~+-]{1,64}\z", RegexOptions.CultureInvariant)]
	private static partial Regex Nickname();
}
