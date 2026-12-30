// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.ContainerRuntimes.Models;

namespace GoldBull.ContainerLab;

/// <summary>
/// Docker-free unit tests of <see cref="ContainerLabOrphanSweeper"/>'s pure, internal extraction/matching logic
/// (<see cref="ContainerLabOrphanSweeper.ExtractOwnership"/>, <see cref="ContainerLabOrphanSweeper.IsOwnedManagementNetwork"/>) and of how it tells an
/// orphaned lab from one in use (<see cref="ContainerLabOrphanSweeper.IsLiveHelperState"/>, <see cref="ContainerLabOrphanSweeper.FindLiveLabNames"/>,
/// <see cref="ContainerLabOrphanSweeper.SelectOrphans"/>). The rest of
/// <see cref="ContainerLabOrphanSweeper.SweepOrphansAsync(CancellationToken)"/> needs a real Docker daemon and is covered instead by
/// <c>Docker/ContainerLabOrphanSweeperDockerTests</c>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ContainerLabOrphanSweeperTests
{
	/// <summary>Verifies that a container carrying both labels contributes its ID, lab name, and lab ID.</summary>
	[Fact]
	public void ExtractOwnership_WithBothLabels_ContributesIdLabNameAndLabId()
	{
		// Arrange
		ContainerListResponse container = new()
		{
			ID = "container-1",
			Labels = new Dictionary<string, string>
			{
				[ContainerLabEnvironment.OWNERSHIP_LABEL_KEY] = "my-lab-abcd1234",
				[ContainerLabEnvironment.RUN_ID_LABEL_KEY] = "abcd1234",
			},
		};

		// Act
		(HashSet<string> containerIds, HashSet<string> labNames, HashSet<string> labIds) = ContainerLabOrphanSweeper.ExtractOwnership([container]);

		// Assert
		Assert.Equal(["container-1"], containerIds);
		Assert.Equal(["my-lab-abcd1234"], labNames);
		Assert.Equal(["abcd1234"], labIds);
	}

	/// <summary>Verifies that a container missing the run-id label (the helper container itself never carries it) still contributes its ID and lab name.</summary>
	[Fact]
	public void ExtractOwnership_WithoutRunIdLabel_StillContributesIdAndLabName()
	{
		// Arrange
		ContainerListResponse helperContainer = new()
		{
			ID = "helper-1",
			Labels = new Dictionary<string, string>
			{
				[ContainerLabEnvironment.OWNERSHIP_LABEL_KEY] = "my-lab-abcd1234",
			},
		};

		// Act
		(HashSet<string> containerIds, HashSet<string> labNames, HashSet<string> labIds) = ContainerLabOrphanSweeper.ExtractOwnership([helperContainer]);

		// Assert
		Assert.Equal(["helper-1"], containerIds);
		Assert.Equal(["my-lab-abcd1234"], labNames);
		Assert.Empty(labIds);
	}

	/// <summary>Verifies that a container with no labels at all still contributes its ID but neither a lab name nor a lab ID.</summary>
	[Fact]
	public void ExtractOwnership_WithNoLabels_ContributesOnlyId()
	{
		// Arrange
		ContainerListResponse container = new() { ID = "container-1", Labels = new Dictionary<string, string>() };

		// Act
		(HashSet<string> containerIds, HashSet<string> labNames, HashSet<string> labIds) = ContainerLabOrphanSweeper.ExtractOwnership([container]);

		// Assert
		Assert.Equal(["container-1"], containerIds);
		Assert.Empty(labNames);
		Assert.Empty(labIds);
	}

	/// <summary>Verifies that a container with no ID is skipped entirely.</summary>
	[Fact]
	public void ExtractOwnership_WithNoId_IsSkipped()
	{
		// Arrange
		ContainerListResponse container = new()
		{
			ID = string.Empty,
			Labels = new Dictionary<string, string> { [ContainerLabEnvironment.OWNERSHIP_LABEL_KEY] = "my-lab-abcd1234" },
		};

		// Act
		(HashSet<string> containerIds, HashSet<string> labNames, HashSet<string> labIds) = ContainerLabOrphanSweeper.ExtractOwnership([container]);

		// Assert
		Assert.Empty(containerIds);
		Assert.Empty(labNames);
		Assert.Empty(labIds);
	}

	/// <summary>Verifies that two containers sharing the same lab name and lab ID contribute two distinct container IDs but one distinct lab name/ID each.</summary>
	[Fact]
	public void ExtractOwnership_WithTwoNodesOfSameLab_MergesLabNameAndLabIdButKeepsBothContainerIds()
	{
		// Arrange
		ContainerListResponse node1 = new()
		{
			ID = "node-1",
			Labels = new Dictionary<string, string>
			{
				[ContainerLabEnvironment.OWNERSHIP_LABEL_KEY] = "my-lab-abcd1234",
				[ContainerLabEnvironment.RUN_ID_LABEL_KEY] = "abcd1234",
			},
		};
		ContainerListResponse node2 = new()
		{
			ID = "node-2",
			Labels = new Dictionary<string, string>
			{
				[ContainerLabEnvironment.OWNERSHIP_LABEL_KEY] = "my-lab-abcd1234",
				[ContainerLabEnvironment.RUN_ID_LABEL_KEY] = "abcd1234",
			},
		};

		// Act
		(HashSet<string> containerIds, HashSet<string> labNames, HashSet<string> labIds) = ContainerLabOrphanSweeper.ExtractOwnership([node1, node2]);

		// Assert
		Assert.Equal(["node-1", "node-2"], containerIds);
		Assert.Equal(["my-lab-abcd1234"], labNames);
		Assert.Equal(["abcd1234"], labIds);
	}

	/// <summary>Verifies that an empty input produces three empty sets rather than throwing.</summary>
	[Fact]
	public void ExtractOwnership_WithNoContainers_ReturnsEmptySets()
	{
		// Arrange / Act
		(HashSet<string> containerIds, HashSet<string> labNames, HashSet<string> labIds) = ContainerLabOrphanSweeper.ExtractOwnership([]);

		// Assert
		Assert.Empty(containerIds);
		Assert.Empty(labNames);
		Assert.Empty(labIds);
	}

	/// <summary>Verifies that a null containers argument is rejected.</summary>
	[Fact]
	public void ExtractOwnership_WithNullContainers_Throws() =>
		// Arrange / Act / Assert
		Assert.Throws<ArgumentNullException>(() => ContainerLabOrphanSweeper.ExtractOwnership(null!));

	private static ContainerListResponse Helper(string id, string labName, string state) => new()
	{
		ID = id,
		State = state,
		Labels = new Dictionary<string, string> { [ContainerLabEnvironment.OWNERSHIP_LABEL_KEY] = labName },
	};

	private static ContainerListResponse Node(string id, string labName, string labId, string state = "running") => new()
	{
		ID = id,
		State = state,
		Labels = new Dictionary<string, string>
		{
			[ContainerLabEnvironment.OWNERSHIP_LABEL_KEY] = labName,
			[ContainerLabEnvironment.RUN_ID_LABEL_KEY] = labId,
		},
	};

	/// <summary>Verifies which container states keep a lab alive: the running ones and a helper that is only being started, but not an exited or dead one.</summary>
	/// <param name="state">The container state as Docker reports it.</param>
	/// <param name="expected">Whether the state keeps the lab alive.</param>
	[Theory]
	[InlineData("running", true)]
	[InlineData("RUNNING", true)]
	[InlineData("Running", true)]
	[InlineData("restarting", true)]
	[InlineData("paused", true)]
	[InlineData("created", true)]
	[InlineData("exited", false)]
	[InlineData("dead", false)]
	[InlineData("removing", false)]
	[InlineData("", false)]
	[InlineData("unknown-state", false)]
	[InlineData(null, false)]
	public void IsLiveHelperState_ForEachState_MatchesTheDocumentedAliveSet(string? state, bool expected) =>
		// Arrange / Act / Assert
		Assert.Equal(expected, ContainerLabOrphanSweeper.IsLiveHelperState(state));

	/// <summary>Verifies that a running helper container makes its lab live.</summary>
	[Fact]
	public void FindLiveLabNames_WithARunningHelper_ReportsItsLab()
	{
		// Arrange
		ContainerListResponse[] containers = [Helper("helper-1", "lab-a-1111", "running")];

		// Act
		HashSet<string> live = ContainerLabOrphanSweeper.FindLiveLabNames(containers);

		// Assert
		Assert.Equal(["lab-a-1111"], live);
	}

	/// <summary>Verifies that a node container never makes its lab live, however alive it is: only the helper does.</summary>
	[Fact]
	public void FindLiveLabNames_WithOnlyRunningNodes_ReportsNoLiveLab()
	{
		// Arrange
		ContainerListResponse[] containers = [Node("node-1", "lab-a-1111", "1111"), Node("node-2", "lab-a-1111", "1111")];

		// Act
		HashSet<string> live = ContainerLabOrphanSweeper.FindLiveLabNames(containers);

		// Assert
		Assert.Empty(live);
	}

	/// <summary>Verifies that an exited or dead helper container does not keep its lab alive.</summary>
	/// <param name="state">The state of the helper container.</param>
	[Theory]
	[InlineData("exited")]
	[InlineData("dead")]
	public void FindLiveLabNames_WithAHelperThatIsGone_ReportsNoLiveLab(string state)
	{
		// Arrange
		ContainerListResponse[] containers = [Helper("helper-1", "lab-a-1111", state)];

		// Act
		HashSet<string> live = ContainerLabOrphanSweeper.FindLiveLabNames(containers);

		// Assert
		Assert.Empty(live);
	}

	/// <summary>Verifies that a container with no labels, or a blank lab name, makes no lab live.</summary>
	[Fact]
	public void FindLiveLabNames_WithUnlabelledOrBlankContainers_ReportsNoLiveLab()
	{
		// Arrange
		ContainerListResponse[] containers =
		[
			new() { ID = "no-labels", State = "running", Labels = null! },
			new() { ID = "blank-name", State = "running", Labels = new Dictionary<string, string> { [ContainerLabEnvironment.OWNERSHIP_LABEL_KEY] = " " } },
		];

		// Act
		HashSet<string> live = ContainerLabOrphanSweeper.FindLiveLabNames(containers);

		// Assert
		Assert.Empty(live);
	}

	/// <summary>Verifies that a null containers argument is rejected.</summary>
	[Fact]
	public void FindLiveLabNames_WithNullContainers_Throws() =>
		// Arrange / Act / Assert
		Assert.Throws<ArgumentNullException>(() => ContainerLabOrphanSweeper.FindLiveLabNames(null!));

	/// <summary>Verifies that a lab in use (a running helper and running nodes) is skipped entirely: nothing of it is selected for removal.</summary>
	[Fact]
	public void SelectOrphans_WithALiveLab_SelectsNothing()
	{
		// Arrange
		ContainerListResponse[] containers = [Helper("helper-a", "lab-a-1111", "running"), Node("node-a1", "lab-a-1111", "1111"), Node("node-a2", "lab-a-1111", "1111")];

		// Act
		(HashSet<string> containerIds, HashSet<string> labNames, HashSet<string> labIds) = ContainerLabOrphanSweeper.SelectOrphans(containers);

		// Assert
		Assert.Empty(containerIds);
		Assert.Empty(labNames);
		Assert.Empty(labIds);
	}

	/// <summary>Verifies that a lab whose helper container is gone (only its nodes are left, as after a resource reaper removed the helper) is swept: its nodes, name and ID are selected.</summary>
	[Fact]
	public void SelectOrphans_WithALabWhoseHelperIsGone_SelectsItsNodesNameAndId()
	{
		// Arrange
		ContainerListResponse[] containers = [Node("node-b1", "lab-b-2222", "2222"), Node("node-b2", "lab-b-2222", "2222")];

		// Act
		(HashSet<string> containerIds, HashSet<string> labNames, HashSet<string> labIds) = ContainerLabOrphanSweeper.SelectOrphans(containers);

		// Assert
		Assert.Equal(["node-b1", "node-b2"], containerIds);
		Assert.Equal(["lab-b-2222"], labNames);
		Assert.Equal(["2222"], labIds);
	}

	/// <summary>Verifies that an exited helper counts as gone: the lab is an orphan and the exited helper is selected for removal along with the nodes.</summary>
	[Fact]
	public void SelectOrphans_WithAnExitedHelper_TreatsTheLabAsAnOrphan()
	{
		// Arrange
		ContainerListResponse[] containers = [Helper("helper-b", "lab-b-2222", "exited"), Node("node-b1", "lab-b-2222", "2222")];

		// Act
		(HashSet<string> containerIds, HashSet<string> labNames, HashSet<string> labIds) = ContainerLabOrphanSweeper.SelectOrphans(containers);

		// Assert
		Assert.Equal(["helper-b", "node-b1"], containerIds);
		Assert.Equal(["lab-b-2222"], labNames);
		Assert.Equal(["2222"], labIds);
	}

	/// <summary>Verifies that a dead helper counts as gone as well.</summary>
	[Fact]
	public void SelectOrphans_WithADeadHelper_TreatsTheLabAsAnOrphan()
	{
		// Arrange
		ContainerListResponse[] containers = [Helper("helper-b", "lab-b-2222", "dead"), Node("node-b1", "lab-b-2222", "2222", state: "exited")];

		// Act
		(HashSet<string> containerIds, _, _) = ContainerLabOrphanSweeper.SelectOrphans(containers);

		// Assert
		Assert.Equal(["helper-b", "node-b1"], containerIds);
	}

	/// <summary>Verifies that of several labs on one daemon only the orphaned ones are selected: the live lab keeps its helper, nodes and network; the orphans lose theirs.</summary>
	[Fact]
	public void SelectOrphans_WithSeveralLabs_SelectsOnlyTheOrphanedOnes()
	{
		// Arrange
		ContainerListResponse[] containers =
		[
			Helper("helper-a", "lab-a-1111", "running"),
			Node("node-a1", "lab-a-1111", "1111"),
			Node("node-b1", "lab-b-2222", "2222"),
			Helper("helper-c", "lab-c-3333", "exited"),
			Node("node-c1", "lab-c-3333", "3333", state: "exited"),
			Helper("helper-d", "lab-d-4444", "created"),
			Node("node-e1", "lab-e-5555", "5555"),
			Helper("helper-e", "lab-e-5555", "dead"),
		];

		// Act
		(HashSet<string> containerIds, HashSet<string> labNames, HashSet<string> labIds) = ContainerLabOrphanSweeper.SelectOrphans(containers);

		// Assert
		Assert.Equal(["helper-c", "helper-e", "node-b1", "node-c1", "node-e1"], containerIds.Order(StringComparer.Ordinal));
		Assert.Equal(["lab-b-2222", "lab-c-3333", "lab-e-5555"], labNames.Order(StringComparer.Ordinal));
		Assert.Equal(["2222", "3333", "5555"], labIds.Order(StringComparer.Ordinal));
	}

	/// <summary>Verifies that a helper that is only being started (state <c>created</c>) protects its lab: the sweep never removes a helper out from under a deploy that is still starting it.</summary>
	[Fact]
	public void SelectOrphans_WithAHelperThatIsBeingStarted_SelectsNothing()
	{
		// Arrange
		ContainerListResponse[] containers = [Helper("helper-d", "lab-d-4444", "created")];

		// Act
		(HashSet<string> containerIds, HashSet<string> labNames, HashSet<string> labIds) = ContainerLabOrphanSweeper.SelectOrphans(containers);

		// Assert
		Assert.Empty(containerIds);
		Assert.Empty(labNames);
		Assert.Empty(labIds);
	}

	/// <summary>Verifies that a live helper protects only its own lab: a lab with a similar name but no helper is still swept.</summary>
	[Fact]
	public void SelectOrphans_WithALiveHelperOfAnotherLab_StillSelectsTheLabWithNoHelper()
	{
		// Arrange
		ContainerListResponse[] containers = [Helper("helper-a", "lab-a-1111", "running"), Node("node-a-other", "lab-a-1112", "1112")];

		// Act
		(HashSet<string> containerIds, HashSet<string> labNames, _) = ContainerLabOrphanSweeper.SelectOrphans(containers);

		// Assert
		Assert.Equal(["node-a-other"], containerIds);
		Assert.Equal(["lab-a-1112"], labNames);
	}

	/// <summary>Verifies that an empty input selects nothing, and a null input is rejected.</summary>
	[Fact]
	public void SelectOrphans_WithNoContainers_SelectsNothingAndRejectsNull()
	{
		// Arrange / Act
		(HashSet<string> containerIds, HashSet<string> labNames, HashSet<string> labIds) = ContainerLabOrphanSweeper.SelectOrphans([]);

		// Assert
		Assert.Empty(containerIds);
		Assert.Empty(labNames);
		Assert.Empty(labIds);
		Assert.Throws<ArgumentNullException>(() => ContainerLabOrphanSweeper.SelectOrphans(null!));
	}

	/// <summary>Verifies that a network named exactly "clab-mgmt-&lt;labId&gt;" for a confirmed-owned lab ID matches.</summary>
	[Fact]
	public void IsOwnedManagementNetwork_WithExactNameForOwnedLabId_ReturnsTrue()
	{
		// Arrange
		HashSet<string> labIds = new(StringComparer.Ordinal) { "abcd1234" };

		// Act
		bool result = ContainerLabOrphanSweeper.IsOwnedManagementNetwork("clab-mgmt-abcd1234", labIds);

		// Assert
		Assert.True(result);
	}

	/// <summary>Verifies that a "clab-mgmt-" network whose suffix is not one of the confirmed-owned lab IDs does not match — never a bare, host-wide prefix match.</summary>
	[Fact]
	public void IsOwnedManagementNetwork_WithUnownedLabId_ReturnsFalse()
	{
		// Arrange
		HashSet<string> labIds = new(StringComparer.Ordinal) { "abcd1234" };

		// Act
		bool result = ContainerLabOrphanSweeper.IsOwnedManagementNetwork("clab-mgmt-99999999", labIds);

		// Assert
		Assert.False(result);
	}

	/// <summary>Verifies that an unrelated network name never matches, even when an owned lab ID happens to be a substring of it.</summary>
	[Fact]
	public void IsOwnedManagementNetwork_WithUnrelatedNetworkName_ReturnsFalse()
	{
		// Arrange
		HashSet<string> labIds = new(StringComparer.Ordinal) { "abcd1234" };

		// Act
		bool result = ContainerLabOrphanSweeper.IsOwnedManagementNetwork("bridge", labIds);

		// Assert
		Assert.False(result);
	}

	/// <summary>Verifies that a null or empty network name never matches.</summary>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	public void IsOwnedManagementNetwork_WithNullOrEmptyName_ReturnsFalse(string? networkName)
	{
		// Arrange
		HashSet<string> labIds = new(StringComparer.Ordinal) { "abcd1234" };

		// Act
		bool result = ContainerLabOrphanSweeper.IsOwnedManagementNetwork(networkName, labIds);

		// Assert
		Assert.False(result);
	}

	/// <summary>Verifies that a null lab-ID set is rejected.</summary>
	[Fact]
	public void IsOwnedManagementNetwork_WithNullLabIds_Throws() =>
		// Arrange / Act / Assert
		Assert.Throws<ArgumentNullException>(() => ContainerLabOrphanSweeper.IsOwnedManagementNetwork("clab-mgmt-abcd1234", null!));
}
