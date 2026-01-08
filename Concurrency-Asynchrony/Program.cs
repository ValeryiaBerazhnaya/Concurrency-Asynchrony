class Program
{
    static async Task Main()
    {
        var app = new ConcurrentApp();
        await app.RunAsync();

        Console.ReadLine();
    }
}