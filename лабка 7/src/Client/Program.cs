using System.CommandLine;

var clientNameOption = new Option<string>(
    name: "--clientName"
);

var rootCommand = new RootCommand("RIOT CLIENT");
rootCommand.Add(clientNameOption);

var parms = rootCommand.Parse(args);

if (parms.Errors.Count > 0)
{
    foreach (var error in parms.Errors)
    {
        Console.WriteLine(error.Message);
    }
}

var clientName = parms.GetValue(clientNameOption);

if (string.IsNullOrWhiteSpace(clientName))
{
    Console.WriteLine("Client name is required!!!");
    return;
}

var httpClient = new HttpClient();
var serverBaseUrl = "http://localhost:5000";

httpClient.BaseAddress = new Uri(serverBaseUrl);

httpClient.DefaultRequestHeaders.Add(
    "X-Client-Name",
    clientName
);

httpClient.Timeout = TimeSpan.FromSeconds(10);

var clientAPI = new ClientAPI(httpClient);

TimeSpan clockOffset = TimeSpan.FromSeconds(7);
TimeSpan timeCorrection = TimeSpan.Zero;


while (true)
{
    Console.WriteLine("\n============ Menu ============\n");
    Console.WriteLine("1. Create venue\n");
    Console.WriteLine("2. Create event\n");
    Console.WriteLine("3. Create participant\n");
    Console.WriteLine("4. Register participant\n");
    Console.WriteLine("5. Issue ticket\n");
    Console.WriteLine("6. Cancel registration\n");
    Console.WriteLine("7. Synchronize time\n");
    Console.WriteLine("0. Exit\n");

    var choice_opt = Console.ReadLine();

    switch (choice_opt)
    {
        case "1":
            Console.Write("Enter venue name: ");
            var venueName = Console.ReadLine() ?? string.Empty;

            Console.Write("Enter venue address: ");
            var venueAddress = Console.ReadLine() ?? string.Empty;

            await clientAPI.CreateVenue(
                venueName,
                venueAddress
            );
            break;
        case "2":
            Console.Write("Enter event name: ");
            var eventName = Console.ReadLine() ?? string.Empty;

            Console.Write("Enter event description: ");
            var eventDescription = Console.ReadLine() ?? string.Empty;

            Console.Write("Enter event date: ");
            if (!DateTime.TryParse(Console.ReadLine(), out var eventDate))
            {
                Console.WriteLine("Invalid date");
                break;
            }
            eventDate = DateTime.SpecifyKind(eventDate, DateTimeKind.Utc);

            Console.Write("Enter participant count: ");
            if (!int.TryParse(Console.ReadLine(), out var participantCount))
            {
                Console.WriteLine("Invalid participant count");
                break;
            }

            Console.Write("Enter venue id: ");
            if (!int.TryParse(Console.ReadLine(), out var venueId))
            {
                Console.WriteLine("Invalid venue id");
                break;
            }

            await clientAPI.CreateEvent(
                eventName,
                eventDescription,
                eventDate,
                venueId,
                participantCount
            );
            break;
        case "3":
            Console.Write("Enter participant name: ");
            var participantName = Console.ReadLine() ?? string.Empty;

            Console.Write("Enter participant email: ");
            var participantEmail = Console.ReadLine() ?? string.Empty;

            await clientAPI.CreateParticipant(
                participantName,
                participantEmail
            );
            break;
        case "4":
            Console.Write("Enter event id: ");
            if (!int.TryParse(Console.ReadLine(), out var eventId))
            {
                Console.WriteLine("Invalid event id");
                break;
            }

            Console.Write("Enter participant id: ");
            if (!int.TryParse(Console.ReadLine(), out var participantId))
            {
                Console.WriteLine("Invalid participant id");
                break;
            }

            await clientAPI.RegisterParticipant(
                eventId,
                participantId
            );
            break;
        case "5":
            Console.Write("Enter ticket registration id: ");
            if (!int.TryParse(Console.ReadLine(), out var ticketRegistrationId))
            {
                Console.WriteLine("Invalid ticket registration id");
                break;
            }

            await clientAPI.IssueTicket(ticketRegistrationId);
            break;
        case "6":
            Console.Write("Enter cancel registration id: ");
            if (!int.TryParse(Console.ReadLine(), out var cancelRegistrationId))
            {
                Console.WriteLine("Invalid cancel registration id");
                break;
            }

            await clientAPI.CancelRegistration(cancelRegistrationId);
            break;
        case "7":
            var localTime = DateTime.UtcNow + clockOffset;
            var reqTime = DateTime.UtcNow;
            var timeResp = await clientAPI.GetServerTime();
            var respTime = DateTime.UtcNow;
            if (timeResp == null)
            {
                break;
            }

            var serverTime = timeResp.ServerTime;
            var RTT = respTime - reqTime;
            var networkDelay = RTT / 2;
            var clientTimeAtServer = localTime + networkDelay;
            var offset = serverTime - clientTimeAtServer;
            timeCorrection = offset;
            var correctedTime = DateTime.UtcNow + clockOffset + timeCorrection;
            var differenceAfter = clockOffset + timeCorrection;

            Console.WriteLine($"Client local time: {localTime}");
            Console.WriteLine($"Server time: {serverTime}");
            Console.WriteLine($"Req time: {reqTime:HH:mm:ss.fff}");
            Console.WriteLine($"Resp time: {respTime:HH:mm:ss.fff}");
            Console.WriteLine($"RTT: {RTT}");
            Console.WriteLine($"Network delay: {networkDelay}");
            Console.WriteLine($"Offset: {offset}");
            Console.WriteLine($"Corrected time: {correctedTime}");
            Console.WriteLine($"Difference after synchronization: {differenceAfter}");
            break;
        case "0":
            return;
        default:
            Console.WriteLine("Invalid choice. Please try again.");
            break;
    }
}

