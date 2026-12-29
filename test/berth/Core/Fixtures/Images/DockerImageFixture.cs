// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Fixtures.Images;

[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces its type to be public.")]
public sealed class DockerImageFixture : TheoryData<DockerImageFixtureSerializable, string, string>
{
	private const string FOO_BAR_BAZ = "foo/bar/baz";
	private const string BAR_BAZ = "bar/baz";
	private const string BAZ = "baz";
	private const string FEDORA_HTTPD = "fedora/httpd";
	private const string LATEST_TAG = "latest";
	private const string SEM_VER_TAG = "1.0.0";
	private const string CUSTOM_TAG1 = "version1.0";
	private const string CUSTOM_TAG2 = "version1.0.test";
	private const string DOT_SEPARATOR_REGISTRY = "myregistry.azurecr.io";
	private const string PORT_SEPARATOR_REGISTRY = "myregistry:5000";
	private const string DIGEST = "sha256:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
	private const string HUB_IMAGE_NAME_PREFIX_IMPLICIT_LIBRARY = "myregistry.azurecr.io";
	private const string HUB_IMAGE_NAME_PREFIX_EXPLICIT_LIBRARY = "myregistry.azurecr.io/library";

	public DockerImageFixture()
	{
		Add(new DockerImageFixtureSerializable(new DockerImage(FOO_BAR_BAZ, null, SEM_VER_TAG, null)), $"{FOO_BAR_BAZ}:{SEM_VER_TAG}", $"{FOO_BAR_BAZ}:{SEM_VER_TAG}");
		Add(new DockerImageFixtureSerializable(new DockerImage(FOO_BAR_BAZ, null, null, null)), FOO_BAR_BAZ, $"{FOO_BAR_BAZ}:{LATEST_TAG}");
		Add(new DockerImageFixtureSerializable(new DockerImage(FOO_BAR_BAZ, null, null, null)), $"{FOO_BAR_BAZ}:{LATEST_TAG}", $"{FOO_BAR_BAZ}:{LATEST_TAG}");
		Add(new DockerImageFixtureSerializable(new DockerImage(BAR_BAZ, null, SEM_VER_TAG, null)), $"{BAR_BAZ}:{SEM_VER_TAG}", $"{BAR_BAZ}:{SEM_VER_TAG}");
		Add(new DockerImageFixtureSerializable(new DockerImage(BAR_BAZ, null, null, null)), BAR_BAZ, $"{BAR_BAZ}:{LATEST_TAG}");
		Add(new DockerImageFixtureSerializable(new DockerImage(BAR_BAZ, null, null, null)), $"{BAR_BAZ}:{LATEST_TAG}", $"{BAR_BAZ}:{LATEST_TAG}");
		Add(new DockerImageFixtureSerializable(new DockerImage(BAZ, null, SEM_VER_TAG, null)), $"{BAZ}:{SEM_VER_TAG}", $"{BAZ}:{SEM_VER_TAG}");
		Add(new DockerImageFixtureSerializable(new DockerImage(BAZ, null, null, null)), $"{BAZ}:{LATEST_TAG}", $"{BAZ}:{LATEST_TAG}");
		Add(new DockerImageFixtureSerializable(new DockerImage(FOO_BAR_BAZ, DOT_SEPARATOR_REGISTRY, SEM_VER_TAG, null)), $"{DOT_SEPARATOR_REGISTRY}/{FOO_BAR_BAZ}:{SEM_VER_TAG}", $"{DOT_SEPARATOR_REGISTRY}/{FOO_BAR_BAZ}:{SEM_VER_TAG}");
		Add(new DockerImageFixtureSerializable(new DockerImage(FOO_BAR_BAZ, DOT_SEPARATOR_REGISTRY, null, null)), $"{DOT_SEPARATOR_REGISTRY}/{FOO_BAR_BAZ}", $"{DOT_SEPARATOR_REGISTRY}/{FOO_BAR_BAZ}:{LATEST_TAG}");
		Add(new DockerImageFixtureSerializable(new DockerImage(FOO_BAR_BAZ, DOT_SEPARATOR_REGISTRY, null, null)), $"{DOT_SEPARATOR_REGISTRY}/{FOO_BAR_BAZ}:{LATEST_TAG}", $"{DOT_SEPARATOR_REGISTRY}/{FOO_BAR_BAZ}:{LATEST_TAG}");
		Add(new DockerImageFixtureSerializable(new DockerImage(FEDORA_HTTPD, null, CUSTOM_TAG1, null)), $"{FEDORA_HTTPD}:{CUSTOM_TAG1}", $"{FEDORA_HTTPD}:{CUSTOM_TAG1}");
		Add(new DockerImageFixtureSerializable(new DockerImage(FEDORA_HTTPD, null, CUSTOM_TAG2, null)), $"{FEDORA_HTTPD}:{CUSTOM_TAG2}", $"{FEDORA_HTTPD}:{CUSTOM_TAG2}");
		Add(new DockerImageFixtureSerializable(new DockerImage(FEDORA_HTTPD, PORT_SEPARATOR_REGISTRY, CUSTOM_TAG1, null)), $"{PORT_SEPARATOR_REGISTRY}/{FEDORA_HTTPD}:{CUSTOM_TAG1}", $"{PORT_SEPARATOR_REGISTRY}/{FEDORA_HTTPD}:{CUSTOM_TAG1}");
		Add(new DockerImageFixtureSerializable(new DockerImage(FOO_BAR_BAZ, DOT_SEPARATOR_REGISTRY, SEM_VER_TAG, DIGEST)), $"{DOT_SEPARATOR_REGISTRY}/{FOO_BAR_BAZ}:{SEM_VER_TAG}@{DIGEST}", $"{DOT_SEPARATOR_REGISTRY}/{FOO_BAR_BAZ}:{SEM_VER_TAG}@{DIGEST}");
		Add(new DockerImageFixtureSerializable(new DockerImage(FOO_BAR_BAZ, DOT_SEPARATOR_REGISTRY, null, DIGEST)), $"{DOT_SEPARATOR_REGISTRY}/{FOO_BAR_BAZ}@{DIGEST}", $"{DOT_SEPARATOR_REGISTRY}/{FOO_BAR_BAZ}@{DIGEST}");
		Add(new DockerImageFixtureSerializable(new DockerImage(BAR_BAZ, null, null, null, null, HUB_IMAGE_NAME_PREFIX_IMPLICIT_LIBRARY)), $"{HUB_IMAGE_NAME_PREFIX_IMPLICIT_LIBRARY}/{BAR_BAZ}", $"{HUB_IMAGE_NAME_PREFIX_IMPLICIT_LIBRARY}/{BAR_BAZ}:{LATEST_TAG}");
		Add(new DockerImageFixtureSerializable(new DockerImage(BAR_BAZ, null, null, null, null, HUB_IMAGE_NAME_PREFIX_EXPLICIT_LIBRARY)), $"{HUB_IMAGE_NAME_PREFIX_EXPLICIT_LIBRARY}/{BAR_BAZ}", $"{HUB_IMAGE_NAME_PREFIX_EXPLICIT_LIBRARY}/{BAR_BAZ}:{LATEST_TAG}");
	}
}
