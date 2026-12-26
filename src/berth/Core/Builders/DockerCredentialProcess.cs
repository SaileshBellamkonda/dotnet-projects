// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Builders
{
	using System;
	using System.Diagnostics;
	using System.Diagnostics.CodeAnalysis;

	using GoldBull.Berth.Runtimes.Cli;

	internal static class DockerCredentialProcess
	{
		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Any failure of the credential helper means it has no credential to offer.")]
		public static string? Get(string credentialProviderName, string hostname)
		{
			var dockerCredentialStartInfo = new ProcessStartInfo();
			dockerCredentialStartInfo.FileName = "docker-credential-" + credentialProviderName;
			dockerCredentialStartInfo.Arguments = "get";
			dockerCredentialStartInfo.RedirectStandardInput = true;
			dockerCredentialStartInfo.RedirectStandardOutput = true;
			dockerCredentialStartInfo.UseShellExecute = false;

			var dockerCredentialProcess = new Process();
			dockerCredentialProcess.StartInfo = dockerCredentialStartInfo;

			try
			{
				bool started;

				// No start of a process may overlap another one that has made handles inheritable.
				lock (CliRunner.ProcessStartLock)
				{
					started = dockerCredentialProcess.Start();
				}

				if (started)
				{
					dockerCredentialProcess.StandardInput.WriteLine(hostname);
					dockerCredentialProcess.StandardInput.Close();
					return dockerCredentialProcess.StandardOutput.ReadToEnd().Trim();
				}
				else
				{
					throw new InvalidOperationException("Docker not found.");
				}
			}
			catch (Exception)
			{
				return null;
			}
			finally
			{
				dockerCredentialProcess.Dispose();
			}
		}
	}
}
