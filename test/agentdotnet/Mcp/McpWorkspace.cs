// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.IO.Pipelines;
using System.Text.Json;

using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace GoldBull.AgentDotNet.Mcp;

/// <summary>
/// A temporary workspace with its state folder, and a client of the server over in-memory streams.
/// </summary>
internal sealed class McpWorkspace : IDisposable
{
	public string Root { get; } = Directory.CreateTempSubdirectory("agentdotnet-mcp-").FullName;

	public string State { get; } = Directory.CreateTempSubdirectory("agentdotnet-mcp-state-").FullName;

	public McpToolSettings Settings() => new() { Directory = Root, StateFolder = State };

	public async Task WriteAsync(string content, params string[] segments)
	{
		string path = Path.Join([Root, .. segments]);
		Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		await File.WriteAllTextAsync(path, content, TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	public async Task CommitAsync()
	{
		await RunAsync("git", "init", "--quiet").ConfigureAwait(false);
		await RunAsync("git", "add", "--all").ConfigureAwait(false);
		await RunAsync("git", "-c", "user.name=Test", "-c", "user.email=test@example.invalid", "-c", "commit.gpgsign=false", "commit", "--quiet", "-m", "start").ConfigureAwait(false);
	}

	public async Task RunAsync(string program, params string[] arguments)
	{
		using Process process = Process.Start(new ProcessStartInfo(program, arguments) { WorkingDirectory = Root })!;
		await process.WaitForExitAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Equal(0, process.ExitCode);
	}

	public static async Task WithClientAsync(McpToolSettings settings, Func<McpClient, CancellationToken, Task> test)
	{
		Pipe requests = new();
		Pipe responses = new();
		using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		StreamServerTransport transport = new(requests.Reader.AsStream(), responses.Writer.AsStream());
		await using ConfiguredAsyncDisposable transportScope = transport.ConfigureAwait(false);
		Task server = McpToolServer.RunAsync(settings, transport, cancellationToken: stop.Token);

		try
		{
			McpClient client = await McpClient.CreateAsync(
				new StreamClientTransport(requests.Writer.AsStream(), responses.Reader.AsStream()),
				cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(false);
			await using ConfiguredAsyncDisposable clientScope = client.ConfigureAwait(false);

			await test(client, TestContext.Current.CancellationToken).ConfigureAwait(false);
		}
		finally
		{
			await stop.CancelAsync().ConfigureAwait(false);
			await server.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		}
	}

	public static async Task<JsonDocument> CallAsync(
		McpClient client,
		string tool,
		CancellationToken cancellationToken,
		Dictionary<string, object?>? arguments = null)
	{
		CallToolResult result = await client.CallToolAsync(tool, arguments, cancellationToken: cancellationToken).ConfigureAwait(false);

		Assert.NotEqual(true, result.IsError);
		return JsonDocument.Parse(Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text);
	}

	public void Dispose()
	{
		Delete(Root);
		Delete(State);
	}

	// Git marks its object files read-only, and a build server can still hold a file on Windows.
	private static void Delete(string folder)
	{
		try
		{
			foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
			{
				File.SetAttributes(file, FileAttributes.Normal);
			}

			Directory.Delete(folder, true);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
		}
	}
}
