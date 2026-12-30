namespace BuildingBlocks.Messaging;

public sealed class RabbitMqOptions
{
    public string HostName { get; set; } = "rabbitmq";
    public string Exchange { get; set; } = "auction.events";
    public string UserName { get; set; } = "guest";
    public string Password { get; set; } = "guest";
}
