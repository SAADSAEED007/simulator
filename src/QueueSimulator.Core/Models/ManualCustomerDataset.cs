namespace QueueSimulator.Core.Models;

public sealed class ManualCustomerDataset
{
    public ManualCustomerDataset(IEnumerable<ManualCustomerRecord> customers)
    {
        ArgumentNullException.ThrowIfNull(customers);
        Customers = customers.ToList().AsReadOnly();
        Validate();
    }

    public IReadOnlyList<ManualCustomerRecord> Customers { get; }

    public void Validate()
    {
        if (Customers.Count == 0)
        {
            throw new ArgumentException("Manual customer data must contain at least one customer.", nameof(Customers));
        }

        var ids = new HashSet<int>();
        double previousArrival = 0;
        for (int i = 0; i < Customers.Count; i++)
        {
            ManualCustomerRecord customer = Customers[i];
            if (customer.Id <= 0 || !ids.Add(customer.Id))
            {
                throw new ArgumentException("Manual customer IDs must be positive and unique.", nameof(Customers));
            }

            if (!double.IsFinite(customer.ArrivalTime) || customer.ArrivalTime < 0 ||
                (i > 0 && customer.ArrivalTime < previousArrival))
            {
                throw new ArgumentException("Manual arrival times must be finite, non-negative, and non-decreasing.", nameof(Customers));
            }

            if (!double.IsFinite(customer.ServiceDuration) || customer.ServiceDuration <= 0)
            {
                throw new ArgumentException("Manual service durations must be finite and positive.", nameof(Customers));
            }

            previousArrival = customer.ArrivalTime;
        }
    }
}
