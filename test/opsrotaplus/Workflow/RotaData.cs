// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;
using System.Text.Json.Nodes;

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>Answers the two reads a hand-over notice needs and refuses all the others.</summary>
[SuppressMessage("Performance", "CA1852:Seal internal types", Justification = "DispatchProxy derives from it at run time.")]
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "DispatchProxy creates it.")]
internal class RotaData : DispatchProxy
{
	private static readonly DateTime _time = new(2026, 3, 1, 8, 0, 0, DateTimeKind.Utc);

	public static T Create<T>()
		where T : class
		=> Create<T, RotaData>();

	/// <inheritdoc/>
	protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => targetMethod?.Name switch
	{
		nameof(IOpsRotaPlusDataOperations.GetUserByIdAsync) => Task.FromResult<User?>(new User
		{
			Id = (Guid)args![0]!,
			UserId = "ada",
			FullName = "Ada",
			Email = "ada@example.com",
			Metadata = new JsonObject(),
			IsActive = true,
			CreatedAt = _time,
			UpdatedAt = _time,
		}),
		nameof(IOpsRotaPlusDataOperations.GetAssignmentGroupByIdAsync) => Task.FromResult<AssignmentGroup?>(new AssignmentGroup
		{
			Id = (Guid)args![0]!,
			GroupId = "network",
			GroupName = "Network",
			Metadata = new JsonObject(),
			IsActive = true,
			LastRrIndex = 0,
			CreatedAt = _time,
			UpdatedAt = _time,
		}),
		_ => throw new NotSupportedException(targetMethod?.Name),
	};
}
