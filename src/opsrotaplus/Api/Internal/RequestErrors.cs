// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Mail;
using System.Text.Json.Nodes;

using Microsoft.AspNetCore.Http.HttpResults;

namespace GoldBull.OpsRotaPlus.Api.Internal;

// Collects what is wrong with a request, so that one answer names every member at fault.
internal sealed class RequestErrors
{
	private readonly Dictionary<string, List<string>> _errors = new(StringComparer.Ordinal);

	public bool Any => _errors.Count > 0;

	public void Add(string member, string message)
	{
		if (!_errors.TryGetValue(member, out List<string>? messages))
		{
			_errors[member] = messages = [];
		}

		messages.Add(message);
	}

	public void RequireText(string member, string? value)
	{
		if (string.IsNullOrWhiteSpace(value))
		{
			Add(member, "A value is required.");
		}
	}

	// For a change, where a missing value keeps what is stored.
	public void RequireTextIfGiven(string member, string? value)
	{
		if (value is not null)
		{
			RequireText(member, value);
		}
	}

	public void RequireIdentifier(string member, Guid? value)
	{
		if (value == Guid.Empty)
		{
			Add(member, "The identifier must not be empty.");
		}
	}

	public void RequireEmailIfGiven(string member, string? value)
	{
		if (value is not null && (!MailAddress.TryCreate(value, out MailAddress? address) || address.Address != value))
		{
			Add(member, "This is not an e-mail address.");
		}
	}

	public void RequireAtLeast(string member, int? value, int minimum)
	{
		if (value < minimum)
		{
			Add(member, $"The value must be at least {minimum.ToString(CultureInfo.InvariantCulture)}.");
		}
	}

	public void RequireObjectIfGiven(string member, JsonNode? value)
	{
		if (value is not null and not JsonObject)
		{
			Add(member, "The value must be a JSON object.");
		}
	}

	// Only the names of the values are accepted, never their numbers.
	public TEnum? Name<TEnum>(string member, string? value)
		where TEnum : struct, Enum
	{
		if (value is null)
		{
			return null;
		}

		string? name = Array.Find(Enum.GetNames<TEnum>(), candidate => string.Equals(candidate, value, StringComparison.OrdinalIgnoreCase));

		if (name is null)
		{
			Add(member, $"The value must be one of {string.Join(", ", Enum.GetNames<TEnum>())}.");
			return null;
		}

		return Enum.Parse<TEnum>(name);
	}

	public ValidationProblem ToProblem()
		=> TypedResults.ValidationProblem(_errors.ToDictionary(static entry => entry.Key, static entry => entry.Value.ToArray(), StringComparer.Ordinal));
}
