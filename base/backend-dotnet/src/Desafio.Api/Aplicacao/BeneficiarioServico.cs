using Desafio.Api.Dominio;
using Desafio.Api.Infraestrutura;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Desafio.Api.Aplicacao;

public class BeneficiarioServico(AppDbContext db)
{
    private const string CodigoViolacaoDeUnicidade = "23505";
    private const string CodigoPlanoInexistenteOuExcluido = "PL001";
    private const int TamanhoPadrao = 20;
    private const int TamanhoMaximo = 100;

    public async Task<ResultadoPaginado> ListarAsync(
        int? pagina,
        int? tamanho,
        StatusBeneficiario? status,
        Guid? planoId,
        CancellationToken cancellationToken)
    {
        var paginaEfetiva = pagina ?? 1;
        var tamanhoEfetivo = tamanho ?? TamanhoPadrao;

        if (paginaEfetiva < 1)
        {
            throw new ValidacaoException(
                "Parâmetros de paginação inválidos",
                [new DetalheErro("pagina", "invalida")]);
        }

        if (tamanhoEfetivo is < 1 or > TamanhoMaximo)
        {
            throw new ValidacaoException(
                "Parâmetros de paginação inválidos",
                [new DetalheErro("tamanho", "invalido")]);
        }

        var consulta = db.Beneficiarios.AsNoTracking().AsQueryable();

        if (status is not null)
        {
            consulta = consulta.Where(b => b.Status == status);
        }

        if (planoId is not null)
        {
            consulta = consulta.Where(b => b.PlanoId == planoId);
        }

        // Duas consultas ao todo (contagem + página), qualquer que seja o tamanho da página —
        // é isso que cumpre o requisito de "tempo constante" da SPEC seção 3.
        var total = await consulta.CountAsync(cancellationToken);

        var dados = await consulta
            .OrderBy(b => b.DataCadastro)
            .ThenBy(b => b.Id)
            .Skip((paginaEfetiva - 1) * tamanhoEfetivo)
            .Take(tamanhoEfetivo)
            .ToListAsync(cancellationToken);

        return new ResultadoPaginado(dados, total, paginaEfetiva, tamanhoEfetivo);
    }

    public async Task<Beneficiario> ObterAsync(Guid id, CancellationToken cancellationToken)
    {
        return await db.Beneficiarios.FirstOrDefaultAsync(b => b.Id == id, cancellationToken)
               ?? throw new NaoEncontradoException("Beneficiário não encontrado");
    }

    public async Task<Beneficiario> CriarAsync(BeneficiarioRequestDados dados, CancellationToken cancellationToken)
    {
        await GarantirPlanoExisteAsync(dados.PlanoId, cancellationToken);

        var beneficiario = new Beneficiario(dados.NomeCompleto, dados.Cpf, dados.DataNascimento, dados.PlanoId);

        await GarantirCpfDisponivelAsync(beneficiario.Cpf, cancellationToken);
        db.Beneficiarios.Add(beneficiario);
        await SalvarAsync(cancellationToken);

        return beneficiario;
    }

    public async Task<Beneficiario> AtualizarAsync(
        Guid id,
        BeneficiarioAtualizacaoRequestDados dados,
        CancellationToken cancellationToken)
    {
        var beneficiario = await ObterAsync(id, cancellationToken);

        await GarantirPlanoExisteAsync(dados.PlanoId, cancellationToken);

        beneficiario.AtualizarDados(dados.NomeCompleto, dados.DataNascimento, dados.PlanoId, dados.Status);
        await SalvarAsync(cancellationToken);

        return beneficiario;
    }

    public async Task ExcluirAsync(Guid id, CancellationToken cancellationToken)
    {
        var beneficiario = await ObterAsync(id, cancellationToken);

        beneficiario.Excluir();
        await SalvarAsync(cancellationToken);
    }

    // Plano excluído logicamente conta como inexistente (SPEC 4.2): esta consulta respeita o
    // HasQueryFilter de Plano, então um plano excluído simplesmente não é encontrado aqui.
    private async Task GarantirPlanoExisteAsync(Guid? planoId, CancellationToken cancellationToken)
    {
        if (planoId is null || planoId == Guid.Empty)
        {
            // Campo ausente ou GUID vazio: quem reporta isso como 400 é a validação de
            // domínio ao construir/atualizar o beneficiário, não esta checagem de existência.
            return;
        }

        var existe = await db.Planos.AnyAsync(p => p.Id == planoId, cancellationToken);

        if (!existe)
        {
            throw new NaoProcessavelException(
                "Plano informado não existe",
                [new DetalheErro("plano_id", "nao_encontrado")]);
        }
    }

    // CPF de beneficiário excluído continua ocupado (SPEC 2.3), por isso a verificação prévia
    // ignora o filtro de exclusão lógica.
    private async Task GarantirCpfDisponivelAsync(string cpf, CancellationToken cancellationToken)
    {
        var existe = await db.Beneficiarios
            .IgnoreQueryFilters()
            .AnyAsync(b => b.Cpf == cpf, cancellationToken);

        if (existe)
        {
            throw new ConflitoException(
                "Já existe beneficiário cadastrado com esse CPF",
                [new DetalheErro("cpf", "duplicado")]);
        }
    }

    // As verificações prévias (CPF disponível, plano existente) não eliminam a corrida entre
    // duas requisições simultâneas — são só a otimização de caminho feliz. A garantia real é o
    // banco: o índice único de Cpf (violação 23505 → 409) e o gatilho
    // verificar_plano_ativo_beneficiario (código PL001 → 422, ver migration
    // AdicionaTrigger_PlanoAtivoParaBeneficiarios) que recusa qualquer INSERT/UPDATE apontando
    // para um plano inexistente ou excluído entre a checagem e o SaveChangesAsync.
    private async Task SalvarAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException excecao) when (EhViolacaoDeUnicidade(excecao))
        {
            throw new ConflitoException("Já existe beneficiário cadastrado com esse CPF");
        }
        catch (DbUpdateException excecao) when (EhPlanoInexistenteOuExcluido(excecao))
        {
            throw new NaoProcessavelException(
                "Plano informado não existe",
                [new DetalheErro("plano_id", "nao_encontrado")]);
        }
    }

    private static bool EhViolacaoDeUnicidade(DbUpdateException excecao) =>
        excecao.InnerException is PostgresException postgres &&
        postgres.SqlState == CodigoViolacaoDeUnicidade;

    private static bool EhPlanoInexistenteOuExcluido(DbUpdateException excecao) =>
        excecao.InnerException is PostgresException postgres &&
        postgres.SqlState == CodigoPlanoInexistenteOuExcluido;
}

public sealed record BeneficiarioRequestDados(string? NomeCompleto, string? Cpf, string? DataNascimento, Guid? PlanoId);

public sealed record BeneficiarioAtualizacaoRequestDados(
    string? NomeCompleto,
    string? DataNascimento,
    Guid? PlanoId,
    StatusBeneficiario? Status);

public sealed record ResultadoPaginado(IReadOnlyList<Beneficiario> Dados, int Total, int Pagina, int Tamanho);
