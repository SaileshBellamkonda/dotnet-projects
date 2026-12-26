// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Testing;

[PublicAPI]
public static class CommonImages
{
	public static readonly IImage Ryuk = new DockerImage("testcontainers/ryuk:0.14.0");

	public static readonly IImage HelloWorld = new DockerImage("testcontainers/helloworld:1.3.0");

	public static readonly IImage DockerCli = new DockerImage("docker:29.8.1-cli");

	public static readonly IImage DockerDind = new DockerImage("docker:29.8.1-dind");

	public static readonly IImage Alpine = new DockerImage("alpine:3.20.0");

	public static readonly IImage Socat = new DockerImage("alpine/socat:1.8.0.3");

	public static readonly IImage Curl = new DockerImage("curlimages/curl:8.00.1");

	public static readonly IImage Nginx = new DockerImage("nginx:1.26.3-alpine3.20");

	public static readonly IImage ServerCore = new DockerImage("mcr.microsoft.com/windows/servercore:ltsc2025");
}
