using System.Globalization;
using PontoFacial.Dominio.Comum;
using PontoFacial.Dominio.Documentos;

namespace PontoFacial.Dominio.Cadastro;

/// <summary>
/// O código pessoal do trabalhador: seis dígitos que ele escolhe e só ele
/// sabe, para se identificar no coletor sem biometria (ADR-0002 e ADR-0018).
/// </summary>
/// <remarks>
/// <para>
/// O domínio só diz que código serve. Quem o guarda é a persistência, com sal,
/// com pimenta e com o limite de tentativas. O código em si não é gravado em
/// lugar nenhum, e o texto deste objeto nunca o mostra.
/// </para>
/// <para>
/// Um código novo não pode ser dos que um colega adivinha: todos os dígitos
/// iguais, uma sequência, um bloco repetido, ou seis dígitos seguidos do
/// próprio CPF. Quem digita o CPF no quiosque o mostra a quem está atrás na
/// fila.
/// </para>
/// </remarks>
public sealed class CodigoPessoal
{
    public const int Tamanho = 6;

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private CodigoPessoal(string digitos) => Digitos = digitos;

    /// <summary>Os seis dígitos, só para quem confere o código.</summary>
    internal string Digitos { get; }

    /// <summary>O código que o trabalhador escolheu, pelas regras de um código novo.</summary>
    public static CodigoPessoal Novo(string texto, Cpf trabalhador)
    {
        ArgumentNullException.ThrowIfNull(trabalhador);

        var codigo = Digitado(texto);
        var digitos = codigo.Digitos;

        if (digitos.All(digito => digito == digitos[0]))
        {
            throw new ExcecaoDeDominio("O código pessoal não pode ter todos os dígitos iguais.");
        }

        if (EhSequencia(digitos, 1) || EhSequencia(digitos, -1))
        {
            throw new ExcecaoDeDominio("O código pessoal não pode ser uma sequência, como 123456 ou 654321.");
        }

        if ((digitos[..2] == digitos[2..4] && digitos[2..4] == digitos[4..]) || digitos[..3] == digitos[3..])
        {
            throw new ExcecaoDeDominio("O código pessoal não pode repetir um bloco, como 121212 ou 123123.");
        }

        if (trabalhador.Numero.Contains(digitos, StringComparison.Ordinal))
        {
            throw new ExcecaoDeDominio("O código pessoal não pode estar dentro do CPF: quem vê o CPF digitado o adivinharia.");
        }

        return codigo;
    }

    /// <summary>
    /// O código como foi digitado no coletor, para conferir: só precisa ter
    /// seis dígitos. As regras de um código novo não valem aqui, porque quem
    /// confere não deve dizer, pela recusa, como é o código guardado.
    /// </summary>
    public static CodigoPessoal Digitado(string texto)
    {
        ArgumentNullException.ThrowIfNull(texto);

        if (texto.Length != Tamanho || !texto.All(char.IsAsciiDigit))
        {
            throw new ExcecaoDeDominio(string.Create(PtBr, $"O código pessoal tem {Tamanho} dígitos, só números."));
        }

        return new CodigoPessoal(texto);
    }

    /// <summary>Nunca os dígitos: o código não aparece em log nem em mensagem.</summary>
    public override string ToString() => new('•', Tamanho);

    private static bool EhSequencia(string digitos, int passo)
    {
        for (var i = 1; i < digitos.Length; i++)
        {
            if (digitos[i] - digitos[i - 1] != passo)
            {
                return false;
            }
        }

        return true;
    }
}
