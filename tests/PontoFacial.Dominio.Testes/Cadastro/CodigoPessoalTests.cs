using PontoFacial.Dominio.Cadastro;
using PontoFacial.Dominio.Comum;

namespace PontoFacial.Dominio.Testes.Cadastro;

public sealed class CodigoPessoalTests
{
    [Fact]
    public void O_codigo_tem_seis_digitos_e_nunca_aparece_no_texto()
    {
        var codigo = CodigoPessoal.Novo("402719", Exemplos.Joao.Cpf);

        Assert.Equal("402719", codigo.Digitos);
        Assert.Equal("••••••", codigo.ToString());
        Assert.DoesNotContain("402719", $"{codigo}", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("12345")]
    [InlineData("1234567")]
    [InlineData("12a456")]
    [InlineData("１２３４５６")]
    [InlineData(" 40271")]
    [InlineData("")]
    public void O_que_nao_sao_seis_digitos_e_recusado_no_cadastro_e_na_conferencia(string texto)
    {
        var novo = Assert.Throws<ExcecaoDeDominio>(() => CodigoPessoal.Novo(texto, Exemplos.Joao.Cpf));
        var digitado = Assert.Throws<ExcecaoDeDominio>(() => CodigoPessoal.Digitado(texto));

        Assert.Equal("O código pessoal tem 6 dígitos, só números.", novo.Message);
        Assert.Equal(novo.Message, digitado.Message);
    }

    [Theory]
    [InlineData("000000", "O código pessoal não pode ter todos os dígitos iguais.")]
    [InlineData("777777", "O código pessoal não pode ter todos os dígitos iguais.")]
    [InlineData("123456", "O código pessoal não pode ser uma sequência, como 123456 ou 654321.")]
    [InlineData("456789", "O código pessoal não pode ser uma sequência, como 123456 ou 654321.")]
    [InlineData("987654", "O código pessoal não pode ser uma sequência, como 123456 ou 654321.")]
    [InlineData("121212", "O código pessoal não pode repetir um bloco, como 121212 ou 123123.")]
    [InlineData("408408", "O código pessoal não pode repetir um bloco, como 121212 ou 123123.")]
    [InlineData("529982", "O código pessoal não pode estar dentro do CPF: quem vê o CPF digitado o adivinharia.")]
    [InlineData("224725", "O código pessoal não pode estar dentro do CPF: quem vê o CPF digitado o adivinharia.")]
    public void O_codigo_que_um_colega_adivinharia_e_recusado(string texto, string mensagem)
    {
        // O CPF do João é 529.982.247-25.
        var erro = Assert.Throws<ExcecaoDeDominio>(() => CodigoPessoal.Novo(texto, Exemplos.Joao.Cpf));

        Assert.Equal(mensagem, erro.Message);
    }

    [Theory]
    [InlineData("123457")]
    [InlineData("890123")]
    [InlineData("121213")]
    [InlineData("982247")]
    public void Quase_uma_regra_nao_e_a_regra(string texto)
    {
        // 982247 está no CPF do João, mas não no da Maria.
        Assert.Equal(texto, CodigoPessoal.Novo(texto, Exemplos.Maria.Cpf).Digitos);
    }

    [Fact]
    public void Na_conferencia_o_codigo_fraco_digitado_e_so_um_codigo()
    {
        /*
         * Quem confere não diz, pela recusa, que o código digitado nem poderia
         * ser o guardado: 123456 é conferido como qualquer outro, e não confere.
         */
        Assert.Equal("123456", CodigoPessoal.Digitado("123456").Digitos);
    }
}
