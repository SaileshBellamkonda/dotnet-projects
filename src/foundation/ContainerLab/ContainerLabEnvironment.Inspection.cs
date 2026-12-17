// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Docker.DotNet;
using Docker.DotNet.Models;

using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Containers;

namespace GoldBull.ContainerLab;

public static partial class ContainerLabEnvironment
{
	// For the dict-keyed shape, `inspect --format json` reports a node's `name` field as the FULL container name
	// containerlab derives (`<prefix>-<lab>-<node>`, prefix defaulting to "clab" when the topology does not set
	// one), never the bare topology node name, so the nodes are compared by that full name. The brief bounded retry
	// covers the small gap that can remain between `deploy` returning and `inspect` reflecting every node.
	private const int CONFIRM_NODES_MAX_ATTEMPTS = 3;
	private const string DEFAULT_PREFIX = "clab";

	private static async Task ConfirmNodesReportedAsync(
		Runner.ContainerLabHelperContainer helper,
		string topologyPath,
		string? prefix,
		string resolvedLabName,
		IEnumerable<string> expectedNodeNames,
		CancellationToken cancellationToken)
	{
		List<string> expectedContainerNames = [.. expectedNodeNames.Select(nodeName => $"{prefix ?? DEFAULT_PREFIX}-{resolvedLabName}-{nodeName}")];
		string lastStdout = string.Empty;

		for (int attempt = 1; attempt <= CONFIRM_NODES_MAX_ATTEMPTS; attempt++)
		{
			ExecResult inspectResult = await helper.ExecAsync(
				WithContainerlabBinary(Runner.ContainerLabArgumentBuilder.BuildInspect(topologyPath)), cancellationToken).ConfigureAwait(false);
			if (inspectResult.ExitCode != 0)
			{
				throw Exceptions.ContainerLabException.Create(
					Exceptions.ContainerLabErrorCodes.COMMAND_FAILED,
					$"containerlab inspect exited with code {inspectResult.ExitCode}: {inspectResult.Stderr}");
			}

			lastStdout = inspectResult.Stdout;
			IReadOnlyList<Inspect.ContainerLabNodeStatus> nodes = ParseInspectNodes(lastStdout);
			HashSet<string> reportedNames = new(nodes.Select(static node => node.Name), StringComparer.Ordinal);
			if (expectedContainerNames.TrueForAll(reportedNames.Contains))
			{
				return;
			}

			if (attempt < CONFIRM_NODES_MAX_ATTEMPTS)
			{
				await Task.Delay(_confirmNodesRetryDelay, cancellationToken).ConfigureAwait(false);
			}
		}

		throw Exceptions.ContainerLabException.Create(
			Exceptions.ContainerLabErrorCodes.UNKNOWN,
			$"containerlab deploy succeeded but not every expected node was reported by inspect after {CONFIRM_NODES_MAX_ATTEMPTS} attempt(s). Raw stdout of the last attempt: {lastStdout}");
	}

	/// <summary>
	/// Parses <c>containerlab inspect --format json</c> output, which may be either a flat array of nodes or an
	/// object keyed by lab name whose values are arrays of nodes (the raw wire shape is unverified; both are
	/// registered in <see cref="Inspect.ContainerLabJsonContext"/>).
	/// </summary>
	internal static IReadOnlyList<Inspect.ContainerLabNodeStatus> ParseInspectNodes(string stdout)
	{
		try
		{
			List<Inspect.ContainerLabNodeStatus>? flat = JsonSerializer.Deserialize(
				stdout, Inspect.ContainerLabJsonContext.Instance.ListContainerLabNodeStatus);
			if (flat is not null)
			{
				return flat;
			}
		}
		catch (JsonException)
		{
			// Fall through to the keyed-object shape below.
		}

		try
		{
			Dictionary<string, List<Inspect.ContainerLabNodeStatus>>? keyed = JsonSerializer.Deserialize(
				stdout, Inspect.ContainerLabJsonContext.Instance.DictionaryStringListContainerLabNodeStatus);
			if (keyed is not null)
			{
				return [.. keyed.Values.SelectMany(static list => list)];
			}
		}
		catch (JsonException)
		{
			// Neither candidate shape matched; the caller surfaces this as ContainerLabErrorCodes.UNKNOWN.
		}

		throw Exceptions.ContainerLabException.Create(
			Exceptions.ContainerLabErrorCodes.UNKNOWN,
			"containerlab inspect --format json output matched neither candidate wire shape this library models.");
	}
}
