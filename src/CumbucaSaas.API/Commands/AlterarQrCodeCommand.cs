using CumbucaSaas.API.PerfilUsuario;
using CumbucaSaas.Domain.Aggregates.EstudanteAggregate;
using FluentResults;
using FluentValidation;
using MediatR;

namespace CumbucaSaas.API.Commands;

/// <summary>
/// PUT /api/qrcode (com a imagem) e DELETE /api/qrcode (Imagem nula): o estudante logado
/// guarda ou remove a foto do QR Code que usa para pagar no restaurante. A imagem vai para o
/// bucket privado das fotos de perfil, em "estudantes/{id}"; a anterior é apagada depois que a
/// nova está gravada.
/// </summary>
public sealed record AlterarQrCodeCommand(int EstudanteId, FotoEnviada? Imagem) : IRequest<Result>;

public sealed class AlterarQrCodeCommandValidator : AbstractValidator<AlterarQrCodeCommand>
{
    public AlterarQrCodeCommandValidator()
    {
        RuleFor(c => c.EstudanteId).GreaterThan(0);
        When(c => c.Imagem is not null, () =>
        {
            RuleFor(c => c.Imagem!.ContentType)
                .Must(tipo => PerfilOptions.TiposFoto.ContainsKey(tipo))
                .OverridePropertyName("Imagem")
                .WithMessage("A foto do QR Code precisa ser JPG, PNG ou WebP.");

            RuleFor(c => c.Imagem!.Tamanho)
                .InclusiveBetween(1, PerfilOptions.FotoTamanhoMaximo)
                .OverridePropertyName("Imagem")
                .WithMessage($"A foto do QR Code pode ter no máximo {PerfilOptions.FotoTamanhoMaximo / (1024 * 1024)} MB.");
        });
    }
}

public sealed class AlterarQrCodeCommandHandler(IEstudanteRepository estudantes, IFotosPerfil fotos)
    : IRequestHandler<AlterarQrCodeCommand, Result>
{
    public async Task<Result> Handle(AlterarQrCodeCommand command, CancellationToken cancellationToken)
    {
        var estudante = await estudantes.ObterAsync(command.EstudanteId, cancellationToken);
        if (estudante is null)
        {
            return Result.Fail(new NaoEncontradoError("Cadastro de estudante não encontrado."));
        }

        // A imagem sobe primeiro; se a gravação no banco falhar, ela é apagada.
        string? nova = null;
        if (command.Imagem is not null)
        {
            nova = await fotos.SalvarAsync(
                $"estudantes/{estudante.Id}", command.Imagem.Conteudo, command.Imagem.ContentType, cancellationToken);
        }

        string? antiga;
        try
        {
            antiga = estudante.DefinirQrCode(nova);
            await estudantes.UnitOfWork.SaveEntitiesAsync(cancellationToken);
        }
        catch
        {
            if (nova is not null)
            {
                await fotos.RemoverAsync(nova);
            }

            throw;
        }

        if (antiga is not null && antiga != nova)
        {
            await fotos.RemoverAsync(antiga);
        }

        return Result.Ok();
    }
}
