// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Security;

/// <summary>
/// Tests that the name patterns of the store queries are out of reach of JSON.
/// </summary>
/// <remarks>
/// The purge and cleanup routes bind these records straight from the request body. A caller who could set the patterns
/// there could widen what the server lets them see.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NameFilterContractTests
{
	/// <summary>Gets every record that carries name patterns, with a body holding its required members.</summary>
	/// <value>One row per record.</value>
	public static TheoryData<Type, string> Records => new()
	{
		{ typeof(WorkflowQuery), "{}" },
		{ typeof(WorkflowEntityQuery), "{}" },
		{ typeof(WorkflowApprovalQuery), "{}" },
		{ typeof(WorkflowTrendQuery), """{"timeFrom":"2026-01-01T00:00:00Z","timeTo":"2026-01-02T00:00:00Z","bucket":"01:00:00"}""" },
		{ typeof(WorkflowPurgeFilter), """{"createdTimeFrom":"2026-01-01T00:00:00Z","runtimeStatus":[]}""" },
		{ typeof(EntityCleanupRequest), """{"releaseOrphanedLocks":true,"removeEmptyEntities":true}""" },
		{ typeof(EntityCleanupApplyRequest), """{"instanceIds":[]}""" },
	};

	[Theory]
	[MemberData(nameof(Records))]
	public void Deserialize_BodyNamingThePatterns_LeavesThemNull(Type type, string requiredMembers)
	{
		ArgumentNullException.ThrowIfNull(type);

		foreach (string member in (string[])["allowedNamePatterns", "AllowedNamePatterns"])
		{
			JsonObject body = JsonNode.Parse(requiredMembers)!.AsObject();
			body[member] = new JsonArray("*");

			object record = JsonSerializer.Deserialize(body.ToJsonString(), type, JsonSerializerOptions.Web)!;

			Assert.Null(Patterns(type).GetValue(record));
		}
	}

	[Theory]
	[MemberData(nameof(Records))]
	public void Serialize_RecordWithPatterns_LeavesThemOut(Type type, string requiredMembers)
	{
		ArgumentNullException.ThrowIfNull(type);

		object record = JsonSerializer.Deserialize(requiredMembers, type, JsonSerializerOptions.Web)!;
		Patterns(type).SetValue(record, (string[])["Orders"]);

		string json = JsonSerializer.Serialize(record, type, JsonSerializerOptions.Web);

		Assert.DoesNotContain("allowedNamePatterns", json, StringComparison.OrdinalIgnoreCase);
	}

	// A member on the marker would be a member every filtering store has to add.
	[Fact]
	public void IWorkflowNameFilteringStore_Marker_HasNoMembers()
	{
		Assert.True(typeof(IWorkflowNameFilteringStore).IsInterface);
		Assert.Empty(typeof(IWorkflowNameFilteringStore).GetMembers());
	}

	private static PropertyInfo Patterns(Type type)
		=> type.GetProperty(nameof(WorkflowQuery.AllowedNamePatterns))!;
}
