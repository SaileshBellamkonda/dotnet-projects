// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ContainerLab.Inspect;

/// <summary>
/// Docker-free round-trip tests of <see cref="ContainerLabJsonContext"/>'s source-generated metadata for the <c>inspect --format json</c> DTOs. These exercise
/// the source-generated (de)serialization path itself, not any claim about the real wire shape — see the UNVERIFIED SHAPE remarks on
/// <see cref="ContainerLabNodeStatus"/> and <see cref="ContainerLabInspectResult"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ContainerLabJsonContextTests
{
	/// <summary>Verifies that a documented field name (<c>lab_name</c>, snake_case) deserializes into the corresponding property.</summary>
	[Fact]
	public void Deserialize_SingleNode_MapsDocumentedFieldNames()
	{
		// Arrange
		const string json = """
			{
				"lab_name": "my-lab",
				"labPath": "lab.clab.yml",
				"absLabPath": "/work/lab.clab.yml",
				"name": "r1",
				"container_id": "abc123",
				"image": "alpine:3.20",
				"kind": "linux",
				"state": "running",
				"status": "Up 2 minutes",
				"ipv4_address": "172.20.20.2/24",
				"ipv6_address": null,
				"owner": "tester"
			}
			""";

		// Act
		ContainerLabNodeStatus? node = JsonSerializer.Deserialize(json, ContainerLabJsonContext.Instance.ContainerLabNodeStatus);

		// Assert
		Assert.NotNull(node);
		Assert.Equal("my-lab", node.LabName);
		Assert.Equal("r1", node.Name);
		Assert.Equal("abc123", node.ContainerId);
		Assert.Equal("alpine:3.20", node.Image);
		Assert.Equal("linux", node.Kind);
		Assert.Equal("running", node.State);
		Assert.Equal("Up 2 minutes", node.Status);
		Assert.Equal("172.20.20.2/24", node.Ipv4Address);
		Assert.Null(node.Ipv6Address);
		Assert.Equal("tester", node.Owner);
	}

	/// <summary>Verifies that a flat JSON array of nodes deserializes through the source-generated <c>List&lt;ContainerLabNodeStatus&gt;</c> metadata.</summary>
	[Fact]
	public void Deserialize_FlatArrayShape_DeserializesThroughListMetadata()
	{
		// Arrange
		const string json = """[{"lab_name":"my-lab","name":"r1"},{"lab_name":"my-lab","name":"r2"}]""";

		// Act
		List<ContainerLabNodeStatus>? nodes = JsonSerializer.Deserialize(json, ContainerLabJsonContext.Instance.ListContainerLabNodeStatus);

		// Assert
		Assert.NotNull(nodes);
		Assert.Equal(2, nodes.Count);
		Assert.Equal(["r1", "r2"], nodes.Select(static node => node.Name));
	}

	/// <summary>Verifies that a lab-name-keyed JSON object deserializes through the source-generated dictionary metadata, as the alternative candidate raw shape.</summary>
	[Fact]
	public void Deserialize_LabNameKeyedShape_DeserializesThroughDictionaryMetadata()
	{
		// Arrange
		const string json = """{"my-lab":[{"lab_name":"my-lab","name":"r1"}]}""";

		// Act
		Dictionary<string, List<ContainerLabNodeStatus>>? byLabName = JsonSerializer.Deserialize(json, ContainerLabJsonContext.Instance.DictionaryStringListContainerLabNodeStatus);

		// Assert
		Assert.NotNull(byLabName);
		List<ContainerLabNodeStatus> nodes = Assert.Single(byLabName).Value;
		Assert.Equal("r1", Assert.Single(nodes).Name);
	}

	/// <summary>Verifies that <see cref="ContainerLabInspectResult"/> itself round-trips through the source-generated context.</summary>
	[Fact]
	public void SerializeThenDeserialize_InspectResult_RoundTrips()
	{
		// Arrange
		ContainerLabInspectResult original = new()
		{
			Nodes =
			[
				new ContainerLabNodeStatus { LabName = "my-lab", Name = "r1", Kind = "linux" },
				new ContainerLabNodeStatus { LabName = "my-lab", Name = "r2", Kind = "linux" },
			],
		};

		// Act
		string json = JsonSerializer.Serialize(original, ContainerLabJsonContext.Instance.ContainerLabInspectResult);
		ContainerLabInspectResult? roundTripped = JsonSerializer.Deserialize(json, ContainerLabJsonContext.Instance.ContainerLabInspectResult);

		// Assert
		Assert.NotNull(roundTripped);
		Assert.Equal(original.Nodes.Count, roundTripped.Nodes.Count);
		Assert.Equal(original.Nodes.Select(static node => node.Name), roundTripped.Nodes.Select(static node => node.Name));
	}
}
