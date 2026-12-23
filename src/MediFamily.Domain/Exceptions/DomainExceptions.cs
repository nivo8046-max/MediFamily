namespace MediFamily.Domain.Exceptions;

public class DomainException : Exception
{
    public DomainException(string message) : base(message)
    {
    }

    public DomainException(string message, Exception innerException) : base(message, innerException)
    {
    }
}

public class InsufficientStockException : DomainException
{
    public Guid MedicationId { get; }
    public int CurrentStock { get; }

    public InsufficientStockException(Guid medicationId, int currentStock)
        : base($"Medication '{medicationId}' has insufficient stock (Current: {currentStock}). Cannot deduct dose.")
    {
        MedicationId = medicationId;
        CurrentStock = currentStock;
    }
}
