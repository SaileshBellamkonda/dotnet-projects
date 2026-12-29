// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf.DTFx.Activities;

/// <summary>
/// The rule that no record of the contract has a member that can hold a credential, by its name or by its type.
/// </summary>
/// <remarks>
/// <para>
/// A request and a result are written to the workflow history and stay there until it is purged, so a member that could hold a secret is a leak by construction. A member is refused when its name says it holds one
/// (<c>Password</c>, <c>Secret</c>, <c>Key</c>, <c>Passphrase</c>, <c>Token</c>, <c>Credential</c>, <c>Certificate</c>, <c>Authorization</c>), and when its type is not one of the plain types of the contract: text, numbers, flags, the enumerations
/// and records of the contract itself, lists of them, and the optional override of the connection target. The record that describes a device of a fleet (<c>DeviceTargetV2</c>) is refused by name because it carries the key of a credential
/// domain and is not a request member. The rule reads types by reflection and follows the records that a record embeds.
/// </para>
/// </remarks>
internal static class NetConfActivitySecretRules
{
	private static readonly Regex _credentialName = new("password|secret|key|passphrase|token|credential|certificate|authorization", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

	private static readonly string[] _notCredentials = ["IdempotencyKey"];

	/// <summary>Finds the members of the given types, and of the records that they embed, that could hold a credential.</summary>
	/// <param name="types">The types to check.</param>
	/// <returns>One line for each member that is refused, naming the type and the member, in the order found.</returns>
	internal static IReadOnlyList<string> FindViolations(IEnumerable<Type> types)
	{
		List<string> violations = [];
		HashSet<Type> visited = [];
		foreach (Type type in types)
		{
			Visit(type, type.Name, visited, violations);
		}

		return violations;
	}

	private static void Visit(Type type, string path, HashSet<Type> visited, List<string> violations)
	{
		if (!visited.Add(type))
		{
			return;
		}

		foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(static property => property.Name != "EqualityContract"))
		{
			string member = $"{path}.{property.Name}";
			if (property.Name == "AdditionalData" && property.PropertyType == typeof(Dictionary<string, object>))
			{
				continue;
			}

			// Neither is a credential: the key is a value that the caller chooses to mark a repeatable request, and the persist id confirms one pending commit and expires with it.
			if (_credentialName.IsMatch(property.Name) && !_notCredentials.Contains(property.Name))
			{
				violations.Add($"{member} has a name that says it holds a credential");
			}

			foreach (Type nested in Unwrap(property.PropertyType))
			{
				if (nested == typeof(DeviceTargetV2))
				{
					violations.Add($"{member} embeds DeviceTargetV2");
				}
				else if (_credentialName.IsMatch(nested.Name))
				{
					violations.Add($"{member} has the type {nested.Name}, which says it holds a credential");
				}
				else if (!IsPlain(nested, type.Assembly))
				{
					violations.Add($"{member} has the type {nested.Name}, which is not a plain type of the contract");
				}
				else if (nested.Assembly == type.Assembly && !nested.IsEnum)
				{
					Visit(nested, member, visited, violations);
				}
			}
		}
	}

	private static bool IsPlain(Type type, Assembly contract) =>
		type == typeof(string)
		|| type == typeof(bool)
		|| type == typeof(int)
		|| type == typeof(DeviceConnectionOverrideV2)
		|| (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IReadOnlyList<>))
		|| (type.Assembly == contract && (type.IsEnum || type.IsSealed));

	private static IEnumerable<Type> Unwrap(Type type)
	{
		Type actual = Nullable.GetUnderlyingType(type) ?? type;
		if (actual.IsGenericType && actual.GetGenericTypeDefinition() == typeof(IReadOnlyList<>))
		{
			yield return actual;
			foreach (Type argument in actual.GetGenericArguments().SelectMany(Unwrap))
			{
				yield return argument;
			}

			yield break;
		}

		yield return actual;
	}
}
