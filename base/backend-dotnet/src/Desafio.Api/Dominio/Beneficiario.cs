using System.Globalization;

namespace Desafio.Api.Dominio;

public enum StatusBeneficiario
{
    ATIVO,
    INATIVO
}

public class Beneficiario
{
    private Beneficiario()
    {
    }

    public Beneficiario(string? nomeCompleto, string? cpf, string? dataNascimento, Guid? planoId)
        : this(Guid.NewGuid(), nomeCompleto, cpf, dataNascimento, planoId)
    {
    }

    public Beneficiario(Guid id, string? nomeCompleto, string? cpf, string? dataNascimento, Guid? planoId)
    {
        var detalhes = new List<DetalheErro>();
        var nome = ValidarNome(nomeCompleto, detalhes);
        var data = ValidarDataNascimento(dataNascimento, detalhes);
        var plano = ValidarPlanoId(planoId, detalhes);
        var cpfValidado = ValidarCpf(cpf, detalhes);

        if (detalhes.Count > 0)
        {
            throw new ValidacaoException("Dados do beneficiário inválidos", detalhes);
        }

        Id = id;
        NomeCompleto = nome;
        Cpf = cpfValidado;
        DataNascimento = data;
        PlanoId = plano;
        Status = StatusBeneficiario.ATIVO;
        DataCadastro = DateTime.UtcNow;
    }

    public Guid Id { get; private set; }

    public string NomeCompleto { get; private set; } = null!;

    public string Cpf { get; private set; } = null!;

    public DateOnly DataNascimento { get; private set; }

    public StatusBeneficiario Status { get; private set; }

    public Guid PlanoId { get; private set; }

    public DateTime DataCadastro { get; private set; }

    public DateTime? ExcluidoEm { get; private set; }

    /// <summary>
    /// Beneficiário INATIVO é um registro congelado: dado cadastral só muda se a própria
    /// requisição também tirar o registro de INATIVO. Mudar só o status é sempre permitido,
    /// mesmo sozinho — é o jeito de reativar (ou inativar) um beneficiário.
    /// </summary>
    public void AtualizarDados(string? nomeCompleto, string? dataNascimento, Guid? planoId, StatusBeneficiario? novoStatus)
    {
        var detalhes = new List<DetalheErro>();
        var nome = ValidarNome(nomeCompleto, detalhes);
        var data = ValidarDataNascimento(dataNascimento, detalhes);
        var plano = ValidarPlanoId(planoId, detalhes);

        if (novoStatus is null)
        {
            detalhes.Add(new DetalheErro("status", "obrigatorio"));
        }

        if (detalhes.Count > 0)
        {
            throw new ValidacaoException("Dados do beneficiário inválidos", detalhes);
        }

        var permaneceInativo = Status == StatusBeneficiario.INATIVO && novoStatus == StatusBeneficiario.INATIVO;
        var dadosCadastraisMudaram = nome != NomeCompleto || data != DataNascimento || plano != PlanoId;

        if (permaneceInativo && dadosCadastraisMudaram)
        {
            throw new ConflitoException(
                "Beneficiário inativo é um registro congelado: mude o status para alterar dados cadastrais",
                [new DetalheErro("status", "registro_congelado")]);
        }

        NomeCompleto = nome;
        DataNascimento = data;
        PlanoId = plano;
        Status = novoStatus!.Value;
    }

    public void Excluir() => ExcluidoEm = DateTime.UtcNow;

    private static string ValidarNome(string? nomeCompleto, List<DetalheErro> detalhes)
    {
        nomeCompleto = nomeCompleto?.Trim() ?? string.Empty;

        if (nomeCompleto.Length == 0)
        {
            detalhes.Add(new DetalheErro("nome_completo", "obrigatorio"));
        }
        else if (nomeCompleto.Length is < 3 or > 120)
        {
            detalhes.Add(new DetalheErro("nome_completo", "tamanho_invalido"));
        }

        return nomeCompleto;
    }

    private static DateOnly ValidarDataNascimento(string? dataNascimento, List<DetalheErro> detalhes)
    {
        if (string.IsNullOrWhiteSpace(dataNascimento) ||
            !DateOnly.TryParseExact(dataNascimento, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var data))
        {
            detalhes.Add(new DetalheErro("data_nascimento", "obrigatorio"));
            return default;
        }

        if (data >= DateOnly.FromDateTime(DateTime.UtcNow))
        {
            detalhes.Add(new DetalheErro("data_nascimento", "data_futura"));
        }

        return data;
    }

    private static Guid ValidarPlanoId(Guid? planoId, List<DetalheErro> detalhes)
    {
        if (planoId is null || planoId == Guid.Empty)
        {
            detalhes.Add(new DetalheErro("plano_id", "obrigatorio"));
            return Guid.Empty;
        }

        return planoId.Value;
    }

    private static string ValidarCpf(string? cpf, List<DetalheErro> detalhes)
    {
        cpf = cpf?.Trim() ?? string.Empty;

        if (!ValidadorDeCpf.EhValido(cpf))
        {
            detalhes.Add(new DetalheErro("cpf", "formato_invalido"));
        }

        return cpf;
    }
}
