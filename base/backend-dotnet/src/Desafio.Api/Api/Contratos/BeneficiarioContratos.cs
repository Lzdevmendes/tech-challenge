using Desafio.Api.Dominio;

namespace Desafio.Api.Api.Contratos;

public sealed record BeneficiarioRequest(string? NomeCompleto, string? Cpf, string? DataNascimento, Guid? PlanoId);

public sealed record BeneficiarioAtualizacaoRequest(
    string? NomeCompleto,
    string? DataNascimento,
    Guid? PlanoId,
    StatusBeneficiario? Status);

public sealed record BeneficiarioResponse(
    Guid Id,
    string NomeCompleto,
    string Cpf,
    string DataNascimento,
    StatusBeneficiario Status,
    Guid PlanoId,
    DateTime DataCadastro)
{
    public static BeneficiarioResponse De(Beneficiario beneficiario) => new(
        beneficiario.Id,
        beneficiario.NomeCompleto,
        beneficiario.Cpf,
        beneficiario.DataNascimento.ToString("yyyy-MM-dd"),
        beneficiario.Status,
        beneficiario.PlanoId,
        beneficiario.DataCadastro);
}

public sealed record BeneficiariosPaginadosResponse(
    IReadOnlyList<BeneficiarioResponse> Dados,
    int Pagina,
    int Tamanho,
    int Total);
