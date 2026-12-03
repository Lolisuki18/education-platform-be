using Application.Interface;

namespace Infrastructure.Services
{
    /// <summary>
    /// Stands in for PayOS in load tests and local experiments: hands out a made-up checkout address without calling anyone.
    /// Enabled with <c>PayOS:UseFakeGateway=true</c>, and the application refuses to start with it in Production, so a real
    /// student can never be sent to a payment page that takes no money.
    /// </summary>
    public class FakePaymentService : IPaymentService
    {
        public Task<string> CreatePaymentLinkAsync(long orderCode, decimal amount, string description) =>
            Task.FromResult($"https://fake-gateway.invalid/checkout/{orderCode}");
    }
}
