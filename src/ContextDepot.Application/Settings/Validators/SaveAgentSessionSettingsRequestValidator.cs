using ContextDepot.Application.Settings.Dtos;
using ContextDepot.Application.Shared.Exceptions;
using FluentValidation;

namespace ContextDepot.Application.Settings.Validators;

public sealed class SaveAgentSessionSettingsRequestValidator : AbstractValidator<SaveAgentSessionSettingsRequest>
{
    public SaveAgentSessionSettingsRequestValidator()
    {
        RuleFor(request => request).Must(request => request.WorkspaceRecoveryHours is int hours
            ? hours is >= 1 and <= 24 && !request.Changes().Any() : request.Changes().Count() == 1)
            .WithErrorCode(ApplicationErrorCodes.InvalidRequest)
            .WithMessage(ApplicationErrorCodes.InvalidRequest);
    }
}
