using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

public class ConcurrentApp
{
    private const int TotalRecords = 50;
    private const int FileCount = 5;

    private readonly string[] files =
        Enumerable.Range(1, FileCount)
                  .Select(i => $"file{i}.txt")
                  .ToArray();

    private readonly ConcurrentDictionary<string, ConcurrentBag<SampleData>> storage =
        new ConcurrentDictionary<string, ConcurrentBag<SampleData>>();

    private int readProgress = 0;

    public List<SampleData> GenerateData()
    {
        return Enumerable.Range(1, TotalRecords)
            .Select(i => new SampleData
            {
                Id = i,
                Value = $"Record {i}"
            })
            .ToList();
    }

    public async Task WriteFilesAsync(List<SampleData> data)
    {
        int chunkSize = TotalRecords / FileCount;
        var tasks = new List<Task>();

        for (int i = 0; i < FileCount; i++)
        {
            int index = i;
            tasks.Add(Task.Run(async () =>
            {
                using var writer = new StreamWriter(files[index], false);
                foreach (var item in data.Skip(index * chunkSize).Take(chunkSize))
                {
                    var json = JsonSerializer.Serialize(item);
                    await writer.WriteLineAsync(json);
                }
            }));
        }

        await Task.WhenAll(tasks);
    }

    public async Task ReadFilesAsync()
    {
        var tasks = files.Select(file => Task.Run(async () =>
        {
            var bag = storage.GetOrAdd(file, _ => new ConcurrentBag<SampleData>());

            var lines = await File.ReadAllLinesAsync(file);
            foreach (var line in lines)
            {
                var item = JsonSerializer.Deserialize<SampleData>(line);
                bag.Add(item);

                Interlocked.Increment(ref readProgress);
                DrawProgressBar(readProgress, TotalRecords);
            }
        }));

        await Task.WhenAll(tasks);
    }

    public Task StartSortingHandlerAsync(CancellationToken token)
    {
        return Task.Run(async () =>
        {
            while (!token.IsCancellationRequested)
            {
                foreach (var key in storage.Keys)
                {
                    if (storage.TryGetValue(key, out var bag))
                    {
                        var sorted = bag.OrderBy(x => x.Id).ToList();

                        storage[key] = new ConcurrentBag<SampleData>(sorted);
                    }
                }

                await Task.Delay(500);
            }
        });
    }

    private void DrawProgressBar(int current, int total)
    {
        const int barSize = 30;
        double percent = (double)current / total;
        int filled = (int)(percent * barSize);

        Console.CursorLeft = 0;
        Console.Write("[");
        Console.Write(new string('#', filled));
        Console.Write(new string('-', barSize - filled));
        Console.Write($"] {current}/{total}");
    }

    public void PrintResult()
    {
        Console.WriteLine("\n\n=== RESULT ===");

        foreach (var pair in storage)
        {
            Console.WriteLine($"\nFile: {pair.Key}");
            foreach (var item in pair.Value)
            {
                Console.WriteLine($"Id={item.Id}, Value={item.Value}");
            }
        }
    }

    public async Task RunAsync()
    {
        var data = GenerateData();

        await WriteFilesAsync(data);

        using var cts = new CancellationTokenSource();
        var sorter = StartSortingHandlerAsync(cts.Token);

        await ReadFilesAsync();

        cts.Cancel();
        await sorter;

        PrintResult();
    }
}