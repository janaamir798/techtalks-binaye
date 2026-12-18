namespace Binaye.Api.Domain;

/// <summary>The one building a treasurer manages (TDD §4.1).</summary>
public class Building
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string City { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
