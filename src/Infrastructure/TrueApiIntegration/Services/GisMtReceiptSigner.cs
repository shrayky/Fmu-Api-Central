using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using CertificateSigning;
using CryptoPro.Security.Cryptography.Pkcs;
using CSharpFunctionalExtensions;
using Domain.Attributes;
using Domain.GisMt.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace TrueApiIntegration.Services;

/// <summary>
/// Отсоединённая подпись тела акта списания сертификатом организации из хранилища КриптоПро.
/// </summary>
[AutoRegisterService(ServiceLifetime.Scoped)]
public class GisMtReceiptSigner(IOrganizationCertificateDirectory certificates) : IGisMtReceiptSigner
{
    private readonly IOrganizationCertificateDirectory _certificates = certificates;

    public Task<Result<string>> Sign(
        string certificate,
        string password,
        string body,
        CancellationToken cancellationToken = default)
    {
        var found = _certificates.Find(certificate);
        if (found.IsFailure)
            return Task.FromResult(Result.Failure<string>(found.Error));

        var selected = found.Value.Certificate;

        try
        {
            var privateKey = GostPrivateKey.Open(selected, password);
            if (privateKey == null)
                return Task.FromResult(Result.Failure<string>("Не удалось получить закрытый ключ ГОСТ из сертификата"));

            var cms = new CpSignedCms(new ContentInfo(Encoding.UTF8.GetBytes(body)), detached: true);
            var signer = new CpCmsSigner(SubjectIdentifierType.IssuerAndSerialNumber, selected, privateKey)
            {
                IncludeOption = X509IncludeOption.EndCertOnly
            };

            cms.ComputeSignature(signer, silent: true);

            return Task.FromResult(Result.Success(Convert.ToBase64String(cms.Encode())));
        }
        catch (Exception ex)
        {
            return Task.FromResult(Result.Failure<string>(ex.Message));
        }
        finally
        {
            selected.Dispose();
        }
    }
}
