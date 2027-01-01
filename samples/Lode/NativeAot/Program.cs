// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.Lode.Sample.NativeAot;

Device device = new(
	"core-sw-01",
	IPAddress.Parse("2001:db8::1"),
	IPEndPoint.Parse("192.0.2.10:830"),
	IPNetwork.Parse("192.0.2.0/24"),
	Protocols.Ssh | Protocols.NetConf,
	new Version(17, 9, 4),
	[10, 20, 30],
	["core", "gateway"],
	new Dictionary<string, long> { ["errors"] = 0, ["restarts"] = 2 },
	("lab", 7),
	TimeSpan.FromHours(30));

byte[] written = LodeSerializer.Serialize(device, DeviceContext.Default);
Console.Write(Encoding.UTF8.GetString(written));

LodeDeserializeResult<Device> read = LodeSerializer.Deserialize<Device>(written, DeviceContext.Default);
if (!read.Succeeded)
{
	foreach (LodeDiagnostic diagnostic in read.Diagnostics)
	{
		await Console.Error.WriteLineAsync($"{diagnostic.Code} {diagnostic.Message}").ConfigureAwait(false);
	}

	return 1;
}

// The collections of a record compare by reference, so the round trip is compared as text.
// A successful read has a value.
bool same = written.AsSpan().SequenceEqual(LodeSerializer.Serialize(read.Value!, DeviceContext.Default));
Console.WriteLine($"round trip: {(same ? "the same" : "different")}");
return same ? 0 : 1;
