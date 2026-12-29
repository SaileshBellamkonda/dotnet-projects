# GoldBull.Berth.Modules.Ollama

A throwaway Ollama server for tests. The package is built on `GoldBull.Berth` and is based on a modified copy of the
Ollama module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
OllamaContainer ollama = new OllamaBuilder("ollama/ollama:0.17.7@sha256:0ff452f6a4c3c5bb4ab063a1db190b261d5834741a519189ed5301d50e4434d1").Build();

await ollama.StartAsync(cancellationToken);

string baseAddress = ollama.GetBaseAddress();
```

The image is large, about 3.4 GB to download for `0.17.7`. It contains no model: pull one through the API before using
it, which downloads it into the container, and read the licence of the model, which is its own. Ollama is published under
the MIT License; the image also holds NVIDIA CUDA libraries, under NVIDIA's license for CUDA. The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
