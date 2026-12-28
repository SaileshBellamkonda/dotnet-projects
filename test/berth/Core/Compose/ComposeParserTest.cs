#nullable enable

using System.Collections.Generic;
using System.IO;

using GoldBull.Berth.Compose;

namespace GoldBull.Berth.Tests.Compose;

public sealed class ComposeParserTest
{
	private static readonly string Folder = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "project"));

	// The shape that "docker compose config --no-path-resolution --format json" writes.
	private const string Project = """
		{
			"name": "demo",
			"networks": { "default": { "name": "demo_default", "ipam": {} } },
			"volumes": { "data": { "name": "demo_data" }, "shared": { "name": "pre", "external": true } },
			"x-common": { "restart": "always" },
			"services": {
				"db": {
					"image": "postgres:17",
					"platform": "linux/amd64",
					"command": ["postgres", "-c", "max_connections=50"],
					"entrypoint": null,
					"environment": { "PASSWORD": "pa$$word", "EMPTY": "", "UNSET": null },
					"ports": [
						{ "mode": "ingress", "target": 5432, "protocol": "tcp" },
						{ "mode": "ingress", "host_ip": "127.0.0.1", "target": 80, "published": "8080", "protocol": "udp" }
					],
					"expose": ["9000", "9001-9002/udp"],
					"volumes": [
						{ "type": "volume", "source": "data", "target": "/var/lib/data", "volume": {} },
						{ "type": "bind", "source": "./init", "target": "/init", "read_only": true, "bind": {} },
						{ "type": "bind", "source": "C:\\win", "target": "c:\\data", "bind": {} },
						{ "type": "tmpfs", "target": "/t", "tmpfs": { "size": "1000" } }
					],
					"networks": { "default": { "aliases": ["database"] } },
					"healthcheck": { "test": ["CMD-SHELL", "pg_isready"], "interval": "5s", "timeout": "1m30s", "start_period": "500ms", "retries": 3 },
					"labels": { "a": "b" },
					"restart": "on-failure:3",
					"user": "1000:1000",
					"working_dir": "/w",
					"cap_add": ["NET_ADMIN"],
					"tmpfs": ["/tmp/x"],
					"hostname": "dbhost"
				},
				"web": {
					"image": "iis",
					"platform": "windows/amd64",
					"command": null,
					"entrypoint": [],
					"networks": { "default": null },
					"depends_on": { "db": { "condition": "service_healthy", "required": true } }
				}
			}
		}
		""";

	[Fact]
	public void SupportedKeysBecomeTheModel()
	{
		ComposeProject project = ComposeParser.Parse(Project, Folder);

		Assert.Equal("demo", project.Name);
		Assert.Equal("demo_default", project.Networks["default"].Name);
		Assert.True(project.Volumes["shared"].External);

		ComposeService db = project.Services["db"];
		Assert.Equal("postgres:17", db.Image);
		Assert.Equal(ComposePlatform.Linux, db.Platform);
		Assert.Equal(["postgres", "-c", "max_connections=50"], db.Command);
		Assert.Null(db.Entrypoint);
		Assert.Equal(new Dictionary<string, string> { ["PASSWORD"] = "pa$word", ["EMPTY"] = string.Empty }, db.Environment);
		Assert.Equal([new ComposePort(5432, "tcp"), new ComposePort(80, "udp", 8080, "127.0.0.1")], db.Ports);
		Assert.Equal([new ComposePort(9000, "tcp"), new ComposePort(9001, "udp"), new ComposePort(9002, "udp")], db.Expose);
		Assert.Equal(
			[
				new ComposeMount("volume", "data", "/var/lib/data"),
				new ComposeMount("bind", Path.Combine(Folder, "init"), "/init", ReadOnly: true),
				new ComposeMount("bind", "C:\\win", "c:\\data"),
				new ComposeMount("tmpfs", null, "/t", Size: 1000),
			],
			db.Mounts);
		Assert.Equal(["database"], db.Networks["default"]);
		Assert.Equal(["CMD-SHELL", "pg_isready"], db.HealthCheck!.Test);
		Assert.Equal(TimeSpan.FromSeconds(5), db.HealthCheck.Interval);
		Assert.Equal(TimeSpan.FromSeconds(90), db.HealthCheck.Timeout);
		Assert.Equal(TimeSpan.FromMilliseconds(500), db.HealthCheck.StartPeriod);
		Assert.Equal(3, db.HealthCheck.Retries);
		Assert.Equal("b", db.Labels["a"]);
		Assert.Equal("on-failure:3", db.Restart);
		Assert.Equal("1000:1000", db.User);
		Assert.Equal("/w", db.WorkingDirectory);
		Assert.Equal(["NET_ADMIN"], db.AddedCapabilities);
		Assert.Equal(["/tmp/x"], db.TemporaryFileSystems);
		Assert.Equal("dbhost", db.Hostname);

		ComposeService web = project.Services["web"];
		Assert.Equal(ComposePlatform.Windows, web.Platform);
		Assert.Null(web.Command);
		Assert.Empty(web.Entrypoint!);
		Assert.Equal(new ComposeDependency(ComposeCondition.Healthy), web.DependsOn["db"]);
		Assert.Null(web.HealthCheck);
	}

	[Theory]
	[InlineData("""{"services":{"a":{"image":"x","deploy":{}}}}""", "services.a.deploy")]
	[InlineData("""{"services":{"a":{"image":"x","build":{"context":"."}}}}""", "services.a.build")]
	[InlineData("""{"services":{"a":{"image":"x","container_name":"c"}}}""", "services.a.container_name")]
	[InlineData("""{"services":{},"secrets":{}}""", "secrets")]
	[InlineData("""{"networks":{"n":{"ipam":{"config":[]}}}}""", "networks.n.ipam.config")]
	[InlineData("""{"services":{"a":{"image":"x","networks":{"n":{"ipv4_address":"10.0.0.2"}}}}}""", "services.a.networks.n.ipv4_address")]
	[InlineData("""{"services":{"a":{"image":"x","healthcheck":{"start_interval":"1s"}}}}""", "services.a.healthcheck.start_interval")]
	[InlineData("""{"services":{"a":{"image":"x","volumes":[{"type":"volume","target":"/v","volume":{"subpath":"s"}}]}}}""", "services.a.volumes.volume.subpath")]
	[InlineData("""{"services":{"a":{"image":"x","ports":[{"target":80,"published":"8000-8010"}]}}}""", "services.a.ports.published")]
	[InlineData("""{"services":{"a":{"image":"x","platform":"darwin/arm64"}}}""", "services.a.platform")]
	public void AnythingElseFailsByName(string json, string key)
	{
		NotSupportedException exception = Assert.Throws<NotSupportedException>(() => ComposeParser.Parse(json, Folder));

		Assert.Contains($"'{key}'", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void AServiceWithoutAnImageFails()
		=> Assert.Throws<NotSupportedException>(() => ComposeParser.Parse("""{"services":{"a":{}}}""", Folder));

	[Theory]
	[InlineData("""{"disable":true}""")]
	[InlineData("""{"test":["NONE"]}""")]
	public void AHealthCheckCanBeSwitchedOff(string check)
	{
		ComposeProject project = ComposeParser.Parse("""{"services":{"a":{"image":"x","healthcheck":""" + check + "}}}", Folder);

		Assert.True(project.Services["a"].HealthCheck!.Disabled);
		Assert.Empty(project.Services["a"].HealthCheck!.Test);
	}
}
