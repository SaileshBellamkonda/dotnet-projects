// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Fixtures.Images;

[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "Theory data of public test classes holds this type, which forces it to be public.")]
public sealed class DockerImageFixtureSerializable : IXunitSerializable
{
	public DockerImageFixtureSerializable()
	{
	}

	public DockerImageFixtureSerializable(IImage image)
	{
		Image = image;
	}

	public IImage Image { get; private set; } = null!;

	public void Deserialize(IXunitSerializationInfo info)
	{
		string? repository = info.GetValue<string>("Repository");
		string? registry = info.GetValue<string>("Registry");
		string? tag = info.GetValue<string>("Tag");
		string? digest = info.GetValue<string>("Digest");
		string? platform = info.GetValue<string>("Platform");
		Image = new DockerImage(repository!, registry, tag, digest, platform);
	}

	public void Serialize(IXunitSerializationInfo info)
	{
		info.AddValue("Repository", Image.Repository);
		info.AddValue("Registry", Image.Registry);
		info.AddValue("Tag", Image.Tag);
		info.AddValue("Digest", Image.Digest);
		info.AddValue("Platform", Image.Platform);
	}
}
