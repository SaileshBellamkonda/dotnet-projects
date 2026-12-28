// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;

namespace GoldBull.Workflow.Steps.Http;

/// <summary>A host with the real connection services and one <c>http</c> connection named <c>crm</c> to a server on the loopback address.</summary>
internal static class HttpStepsPipeline
{
	public static ServiceProvider Create(
		string address,
		Action<HttpStepOptions>? configure = null,
		Action<IServiceCollection>? services = null,
		params (string Key, string Value)[] settings)
	{
		Dictionary<string, string?> values = new()
		{
			["Connections:crm:Type"] = "http",
			["Connections:crm:BaseAddress"] = address,
			["Connections:crm:Network:AllowLoopback"] = "true",
		};
		foreach ((string key, string value) in settings)
		{
			values["Connections:crm:" + key] = value;
		}

		ServiceCollection collection = new();
		collection.AddConnections(new ConfigurationBuilder().AddInMemoryCollection(values).Build());
		new RecordingStepWorkerBuilder(collection).AddHttpSteps("api");
		if (configure is not null)
		{
			collection.Configure("api", configure);
		}

		services?.Invoke(collection);
		return collection.BuildServiceProvider();
	}

	public static Task<HttpDownloadResultV1> DownloadAsync(ServiceProvider services, HttpDownloadRequestV1 request, CancellationToken cancellationToken)
		=> services.GetRequiredKeyedService<IHttpSteps>("api").DownloadV1Async(request, Context("api/Http/Download"), cancellationToken);

	public static Task<HttpResultV1> UploadAsync(ServiceProvider services, HttpUploadRequestV1 request, CancellationToken cancellationToken)
		=> services.GetRequiredKeyedService<IHttpSteps>("api").UploadV1Async(request, Context("api/Http/Upload"), cancellationToken);

	private static StepRunContext Context(string step) => new() { Instance = new WorkflowInstanceId { InstanceId = "test" }, StepName = step };
}
