// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Sample.LowLevel;

byte[] utf8 = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "service.lode")).ConfigureAwait(false);

// The reader reports problems as diagnostics and returns no document when there is an error.
Utf8LodeReader reader = new(utf8, new LodeReaderOptions { SourceName = "service.lode" });
LodeReadResult result = reader.ReadDocument();
if (result.Document is not LodeMap service)
{
	Report(result);
	return 1;
}

Heading("Values:");
Documents.Walk(service, string.Empty);

// Edit: change a number, add an entry, remove one and add an element to a list.
// The file has the list; a value of another kind would end the program here.
LodeList endpoints = (LodeList)service.Entries.First(entry => entry.Key == "endpoints").Value;
LodeTagged metrics = new("Http", new LodeMap([new("port", new LodeInteger(9090))]));
LodeMap edited = service
	.With("replicas", new LodeInteger(3))
	.With("owner", new LodeString("platform"))
	.Without("started")
	.With("endpoints", new LodeList([.. endpoints.Items, metrics]));

Heading("\nEdited:");
Console.Write(Documents.Pretty(edited));
Heading("\nCompact:");
Console.WriteLine(Documents.Compact(edited));

Heading("\nA broken document:");
Report(new Utf8LodeReader("name: \"web\"\nname: \"api\""u8).ReadDocument());
return 0;

static void Heading(string heading)
	=> Console.WriteLine(heading);

static void Report(LodeReadResult result)
{
	foreach (LodeDiagnostic diagnostic in result.Diagnostics)
	{
		Console.WriteLine($"  {diagnostic.Severity} {diagnostic.Code} at line {diagnostic.Line}, column {diagnostic.Column}: {diagnostic.Message}");
	}
}
