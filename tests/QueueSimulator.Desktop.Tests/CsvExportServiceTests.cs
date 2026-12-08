using System.IO;
using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;
using QueueSimulator.Desktop.Services;

namespace QueueSimulator.Desktop.Tests;

public sealed class CsvExportServiceTests
{
    [Fact]
    public void CustomerExportPreservesZeroDiscretePoissonInterarrival()
    {
        string path = Path.Combine(Path.GetTempPath(), $"queuesim-{Guid.NewGuid():N}.csv");
        try
        {
            new CsvExportService().ExportCustomers(path,
            [
                new CustomerResult(1, 0, null, 1, 0, 0, 1, 0, 1, 0, 1, CustomerStatus.Completed, 0, 0),
                new CustomerResult(2, 0, 0, 1, 0, 1, 2, 1, 2, 1, 1, CustomerStatus.Completed, 0, 0)
            ], "Minutes");

            string[] rows = File.ReadAllLines(path);

            Assert.Contains("2,0,0,1,0,1,1,2,1,2,1", rows[2]);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
