using Nerdbank.Streams;
using Newtonsoft.Json.Linq;
using Sagaro.Rules.Cli.Serve;
using Sagaro.Rules.Cli.Tests.Infrastructure;

namespace Sagaro.Rules.Cli.Tests.Serve;

public sealed class Utf8BomSkippingStreamTests
{
    private static readonly byte[] Bom = [0xEF, 0xBB, 0xBF];

    private static async Task<byte[]> ReadAllAsync(Stream stream)
    {
        using MemoryStream copy = new();
        await stream.CopyToAsync(copy, TestContext.Current.CancellationToken);
        return copy.ToArray();
    }

    [Fact]
    public async Task Given_input_that_starts_with_a_utf8_bom_When_read_Then_the_bom_is_skipped()
    {
        await using Utf8BomSkippingStream stream = new(new MemoryStream([.. Bom, .. "Content-Length: 2"u8]));

        (await ReadAllAsync(stream)).ShouldBe("Content-Length: 2"u8.ToArray());
    }

    [Fact]
    public async Task Given_input_without_a_bom_When_read_Then_every_byte_comes_through()
    {
        await using Utf8BomSkippingStream stream = new(new MemoryStream("Content-Length: 2"u8.ToArray()));

        (await ReadAllAsync(stream)).ShouldBe("Content-Length: 2"u8.ToArray());
    }

    [Theory]
    [InlineData(new byte[] { 0xEF, 0xBB })]
    [InlineData(new byte[] { 0xEF, 0xBB, 0x41, 0x42 })]
    [InlineData(new byte[] { 0x41 })]
    [InlineData(new byte[0])]
    public async Task Given_input_that_only_partly_looks_like_a_bom_When_read_Then_it_is_kept(byte[] input)
    {
        await using Utf8BomSkippingStream stream = new(new MemoryStream(input));

        (await ReadAllAsync(stream)).ShouldBe(input);
    }

    [Fact]
    public void Given_a_bom_split_across_reads_When_read_synchronously_Then_it_is_still_skipped()
    {
        using Utf8BomSkippingStream stream = new(new OneByteAtATimeStream([.. Bom, 0x41, 0x42]));
        byte[] buffer = new byte[8];

        int first = stream.Read(buffer, 0, buffer.Length);

        first.ShouldBe(1);
        buffer[0].ShouldBe((byte)0x41);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Given_a_host_that_writes_a_bom_to_stdin_first_When_it_sends_initialize_Then_the_server_answers()
    {
        DirectoryInfo workspace = Directory.CreateTempSubdirectory("sagaro-bom-");
        try
        {
            (Stream client, Stream server) = FullDuplexStream.CreatePair();
            await client.WriteAsync(Bom, TestContext.Current.CancellationToken);
            await using ServeClient serve = ServeClient.Start(client, server);

            JToken initialized = await serve.RequestAsync("initialize", new { workspace = workspace.FullName, clientName = "vs", protocolVersion = 1, watchFiles = false, warmUp = false });

            initialized["protocolVersion"]!.Value<int>().ShouldBe(1, serve.Log);
        }
        finally
        {
            workspace.Delete(recursive: true);
        }
    }

    private sealed class OneByteAtATimeStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override int Read(byte[] buffer, int offset, int count) => base.Read(buffer, offset, Math.Min(count, 1));

        public override int Read(Span<byte> buffer) => base.Read(buffer[..Math.Min(buffer.Length, 1)]);
    }
}
