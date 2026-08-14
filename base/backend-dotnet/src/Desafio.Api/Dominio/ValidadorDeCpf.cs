using System.Text.RegularExpressions;

namespace Desafio.Api.Dominio;

public static partial class ValidadorDeCpf
{
    public static bool EhValido(string cpf)
    {
        if (!FormatoDoCpf().IsMatch(cpf))
        {
            return false;
        }

        // Sequências de dígito repetido fecham os dígitos verificadores matematicamente,
        // mas são inválidas mesmo assim (SPEC 4.1) — precisam ser recusadas antes do cálculo.
        if (cpf.Distinct().Count() == 1)
        {
            return false;
        }

        var digitos = cpf.Select(c => c - '0').ToList();

        return digitos[9] == CalcularDigitoVerificador(digitos, 10)
            && digitos[10] == CalcularDigitoVerificador(digitos, 11);
    }

    private static int CalcularDigitoVerificador(IReadOnlyList<int> digitos, int pesoInicial)
    {
        var soma = 0;

        for (var i = 0; i < pesoInicial - 1; i++)
        {
            soma += digitos[i] * (pesoInicial - i);
        }

        var resto = soma * 10 % 11;

        return resto == 10 ? 0 : resto;
    }

    [GeneratedRegex("^[0-9]{11}$")]
    private static partial Regex FormatoDoCpf();
}
