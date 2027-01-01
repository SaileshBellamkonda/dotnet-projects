// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Sample.AppConfig;

// Each file is bound to AppSettings. A file that does not fit gives diagnostics with a line and a column, not an exception.
foreach (string name in new[] { "settings.lode", "broken-syntax.lode", "broken-values.lode" })
{
	Heading(name);
	byte[] text = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, name)).ConfigureAwait(false);
	LodeDeserializeResult<AppSettings> result = LodeSerializer.Deserialize<AppSettings>(text, SettingsContext.Default, name);

	foreach (LodeDiagnostic diagnostic in result.Diagnostics)
	{
		Console.WriteLine(string.Create(
			CultureInfo.InvariantCulture,
			$"{diagnostic.Source}:{diagnostic.Line}:{diagnostic.Column} {diagnostic.Code} {diagnostic.Message}"));
	}

	if (result.Value is { } settings)
	{
		Print(settings);
	}
}

return 0;

static void Heading(string title) => Console.WriteLine($"== {title}");

static void Print(AppSettings settings)
{
	CultureInfo invariant = CultureInfo.InvariantCulture;
	Console.WriteLine($"service        {settings.ServiceName} ({settings.Stage})");
	Console.WriteLine(string.Create(invariant, $"timeout        {settings.RequestTimeout}"));
	Console.WriteLine(string.Create(invariant, $"starts at      {settings.StartsAt:yyyy-MM-dd HH:mm zzz}"));
	Console.WriteLine(string.Create(invariant, $"maintenance    {settings.MaintenanceDay:yyyy-MM-dd}"));
	Console.WriteLine(string.Create(invariant, $"signing key    {settings.SigningKey.Length} bytes"));
	Console.WriteLine($"logging        {settings.Logging.Level}, scopes {settings.Logging.IncludeScopes}");
	Console.WriteLine(string.Create(invariant, $"max upload     {settings.MaxUploadBytes} bytes"));
	Console.WriteLine(string.Create(invariant, $"connections    {settings.MaxConnections} (default)"));
	Console.WriteLine(string.Create(invariant, $"retry delay    {settings.RetryDelay}"));
}
