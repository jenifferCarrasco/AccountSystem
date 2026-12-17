namespace AccountSystem.Application.Features.Customers;

public class CustomerDto
{
    public Guid Id { get; set; }
    public string Identification { get; set; } = string.Empty;
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public bool IsActive { get; set; }
}
