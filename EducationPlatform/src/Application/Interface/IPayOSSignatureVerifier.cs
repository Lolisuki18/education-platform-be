namespace Application.Interface
{
    public interface IPayOSSignatureVerifier
    {
        bool VerifyWebhookSignature(IDictionary<string, string?> data, string signature, string checksumKey);
    }
}
