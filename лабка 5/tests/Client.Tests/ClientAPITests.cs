namespace Client.Tests;
using System.Threading;

public class ClientApiTests
{
    [Fact]
    public async Task UnavailableServer()
    {
        // arrange
        using var fakeHandler = new FakeHandler();
        var httpClient = new HttpClient(fakeHandler);
        var serverBaseUrl = "http://localhost:5000";
        httpClient.BaseAddress = new Uri(serverBaseUrl);
        var clientAPI = new ClientAPI(httpClient);

        var originalOut = Console.Out;
        var writer = new StringWriter();
        Console.SetOut(writer);

        // act
        try{
            await clientAPI.CreateVenue(
                "Test venue",
                "Test address"
            );

        // assert
            var output = writer.ToString();
            Assert.Contains("Server is unavailable", output);
        }
        finally
        {
            Console.SetOut(originalOut);
        } 
    }
}

public class FakeHandler: HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, 
        CancellationToken cancellationToken
    )
    {
        throw new HttpRequestException("Test connection refused");
    }
}