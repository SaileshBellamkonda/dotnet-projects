// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace GoldBull.Workflow.Api.Endpoints;

/// <content>The instance ids, entity names and entity keys the API refuses.</content>
internal static partial class WorkflowEndpoints
{
	// With the control characters and the length limit, what the database refuses in an instance id.
	private static readonly SearchValues<char> _unstorableCharacters = SearchValues.Create("/\\%.");

	/// <summary>Builds the answer to a request that names an instance id outside <see cref="InstanceIdRule"/>.</summary>
	/// <param name="field">The name of the request field that held the id.</param>
	/// <param name="value">The id, which may be <see langword="null"/>.</param>
	/// <returns>The <c>400</c> problem naming <paramref name="field"/> and stating the rule, or <see langword="null"/> when the id follows it.</returns>
	/// <remarks>The problem never holds the id. Only the routes that create an instance or address an entity call this: an instance's own routes take any id, so one that predates the rule stays readable.</remarks>
	internal static ProblemHttpResult? RefuseInstanceId(string field, string? value)
		=> InstanceIdRule.TryValidate(value, field, out string? reason)
			? null
			: TypedResults.Problem(reason, statusCode: StatusCodes.Status400BadRequest);

	/// <summary>Reports whether the database refuses an instance id, so that no instance holds it and no message can address it.</summary>
	/// <param name="instanceId">The id of the route.</param>
	/// <returns><see langword="true"/> if <paramref name="instanceId"/> holds <c>/</c>, <c>\</c>, <c>%</c>, <c>.</c> or a control character, or is longer than the database takes.</returns>
	/// <remarks>
	/// Narrower than <see cref="InstanceIdRule"/> on purpose: an id the rule refuses and the database takes, one with a space
	/// for example, can belong to an older instance, which its control routes must still reach.
	/// </remarks>
	private static bool StoreCannotHold(string instanceId)
		=> instanceId.AsSpan().ContainsAny(_unstorableCharacters)
			|| instanceId.Any(char.IsControl)
			// The database counts code points.
			|| instanceId.EnumerateRunes().Count() > InstanceIdRule.MAXIMUM_LENGTH;

	/// <summary>Reads the entity name and key of an entity route, or builds the answer that refuses them.</summary>
	/// <param name="entityName">The name segment of the route, with at most one leading <c>@</c>.</param>
	/// <param name="entityKey">The key of the route.</param>
	/// <param name="name">The name without its leading <c>@</c>, which is what <see cref="EntityInstanceId.Format(string, string)"/> takes.</param>
	/// <returns>The <c>400</c> problem naming <c>entityName</c> or <c>entityKey</c>, or <see langword="null"/> when both follow <see cref="InstanceIdRule"/> and the composed id fits.</returns>
	/// <remarks>
	/// Exactly one leading <c>@</c> is tolerated, not any number: trimming would alias <c>@@foo</c> and <c>@foo</c> onto
	/// the same entity. A handler that skipped this would answer <c>500</c>, because <see cref="EntityInstanceId.Format(string, string)"/> throws for what is a bad request.
	/// </remarks>
	private static ProblemHttpResult? RefuseEntityAddress(string entityName, string entityKey, out string name)
	{
		name = entityName.StartsWith('@') ? entityName[1..] : entityName;

		if (!InstanceIdRule.TryValidateEntityName(name, nameof(entityName), out string? reason)
			|| !InstanceIdRule.TryValidateEntityKey(entityKey, nameof(entityKey), out reason))
		{
			return TypedResults.Problem(reason, statusCode: StatusCodes.Status400BadRequest);
		}

		return name.Length + entityKey.Length + 2 > InstanceIdRule.MAXIMUM_LENGTH
			? TypedResults.Problem(
				$"{nameof(entityName)} and {nameof(entityKey)} together must make an entity id of at most {InstanceIdRule.MAXIMUM_LENGTH} characters.",
				statusCode: StatusCodes.Status400BadRequest)
			: null;
	}
}
