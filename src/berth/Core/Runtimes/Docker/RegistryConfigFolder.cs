#nullable enable

using System;
using System.IO;
using System.Text.Json;

using GoldBull.Berth.Runtimes.Cli;

namespace GoldBull.Berth.Runtimes.Docker;

/// <summary>
/// A temporary configuration folder of the <c>docker</c> command, private to the user. Disposing removes it with the
/// credentials the command stored there.
/// </summary>
internal sealed class RegistryConfigFolder : IDisposable
{
	// An entry keeps the command from picking the credential store of the platform on its own.
	private const string Placeholder = "berth.invalid";

	private readonly DirectoryInfo _folder;

	private RegistryConfigFolder(DirectoryInfo folder) => _folder = folder;

	/// <summary>
	/// Gets the path of the folder on the host.
	/// </summary>
	/// <value>The path.</value>
	public string Path => _folder.FullName;

	/// <summary>
	/// Creates the folder. An identity token, which the login command does not take, is written into it.
	/// </summary>
	/// <param name="authConfig">The registry credentials, or <see langword="null" />.</param>
	/// <returns>The folder.</returns>
	public static RegistryConfigFolder Create(Models.AuthConfig? authConfig)
	{
		RegistryConfigFolder folder = new(Directory.CreateTempSubdirectory("berth-"));

		try
		{
			using FileStream file = PrivateFile.Create(System.IO.Path.Combine(folder.Path, "config.json"));
			using Utf8JsonWriter writer = new(file);

			writer.WriteStartObject();
			writer.WriteStartObject("auths");
			writer.WriteStartObject(Placeholder);
			writer.WriteEndObject();

			if (!string.IsNullOrEmpty(authConfig?.IdentityToken) && !string.IsNullOrEmpty(authConfig.ServerAddress))
			{
				writer.WriteStartObject(authConfig.ServerAddress);
				writer.WriteString("identitytoken", authConfig.IdentityToken);
				writer.WriteEndObject();
			}

			writer.WriteEndObject();
			writer.WriteEndObject();
		}
		catch
		{
			folder.Dispose();
			throw;
		}

		return folder;
	}

	/// <summary>
	/// Removes the folder.
	/// </summary>
	public void Dispose() => _folder.Delete(recursive: true);
}
