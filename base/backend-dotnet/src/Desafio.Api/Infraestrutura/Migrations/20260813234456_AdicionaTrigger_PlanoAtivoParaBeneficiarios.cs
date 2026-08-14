using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Desafio.Api.Infraestrutura.Migrations
{
    /// <inheritdoc />
    public partial class AdicionaTrigger_PlanoAtivoParaBeneficiarios : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // A checagem prévia de "o plano existe e não está excluído" (GarantirPlanoExisteAsync)
            // é só a otimização de caminho feliz — sozinha, é um check-then-act: se um DELETE
            // (lógico) de Plano commitar entre essa checagem e o SaveChangesAsync do Beneficiário,
            // nada barra o INSERT/UPDATE. Como a exclusão de Plano é lógica (ExcluidoEm), uma FK
            // comum não ajuda (a linha continua existindo). A garantia real é este gatilho: o
            // próprio Postgres recusa qualquer INSERT/UPDATE de Beneficiario cujo PlanoId aponte
            // para um plano inexistente ou já excluído, na mesma transação do SaveChangesAsync —
            // mesmo espírito da unicidade de CPF (checagem prévia + garantia real no banco).
            migrationBuilder.Sql(
                """
                CREATE OR REPLACE FUNCTION verificar_plano_ativo_beneficiario()
                RETURNS TRIGGER AS $$
                BEGIN
                    IF NEW."PlanoId" IS NOT NULL AND NOT EXISTS (
                        SELECT 1 FROM "Planos" WHERE "Id" = NEW."PlanoId" AND "ExcluidoEm" IS NULL
                    ) THEN
                        RAISE EXCEPTION 'plano_inexistente_ou_excluido' USING ERRCODE = 'PL001';
                    END IF;
                    RETURN NEW;
                END;
                $$ LANGUAGE plpgsql;
                """);

            migrationBuilder.Sql(
                """
                CREATE TRIGGER trg_beneficiarios_verificar_plano_ativo
                BEFORE INSERT OR UPDATE OF "PlanoId" ON "Beneficiarios"
                FOR EACH ROW
                EXECUTE FUNCTION verificar_plano_ativo_beneficiario();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """DROP TRIGGER IF EXISTS trg_beneficiarios_verificar_plano_ativo ON "Beneficiarios";""");

            migrationBuilder.Sql(
                """DROP FUNCTION IF EXISTS verificar_plano_ativo_beneficiario();""");
        }
    }
}
