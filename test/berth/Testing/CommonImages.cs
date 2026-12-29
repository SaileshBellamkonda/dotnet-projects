// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Testing;

[PublicAPI]
public static class CommonImages
{
	public static readonly IImage HelloWorld = new DockerImage("testcontainers/helloworld:1.3.0@sha256:0583316c97e9ce0b4e2e5029c2c5efb4895e0cfdb412c69474ae38a7ab7815d6");

	public static readonly IImage DockerCli = new DockerImage("docker:29.8.1-cli@sha256:018edbc908e08fcc9dbf029c812c34251e9b4719e6f71ca0e5eae2a987d014ca");

	public static readonly IImage DockerDind = new DockerImage("docker:29.8.1-dind@sha256:3f3c01aaaebf7cce837356b688b7c059a4749f10bd7660dec7c58fc454a283f0");

	public static readonly IImage Alpine = new DockerImage("alpine:3.20.0@sha256:77726ef6b57ddf65bb551896826ec38bc3e53f75cdde31354fbffb4f25238ebd");

	public static readonly IImage Socat = new DockerImage("alpine/socat:1.8.0.3@sha256:beb4a68d9e4fe6b0f21ea774a0fde6c31f580dde6368939ed70100c5385b015e");

	public static readonly IImage Curl = new DockerImage("curlimages/curl:8.00.1@sha256:9e886c104cae1072f7874c9c214f77c6758f2e8a477234e32eda5fcbfa41f225");

	public static readonly IImage Nginx = new DockerImage("nginx:1.26.3-alpine3.20@sha256:1eadbb07820339e8bbfed18c771691970baee292ec4ab2558f1453d26153e22d");

	public static readonly IImage ServerCore = new DockerImage("mcr.microsoft.com/windows/servercore:ltsc2025@sha256:ff9b3cd907a8ad1f2634cb194f9687eee3f78698a08c39abb66e9752876f3a95");
}
