using Ardalis.Result;
using Ardalis.Result.FluentValidation;
using FluentValidation;
using TalentScout.Api.Application.Abstractions;
using TalentScout.Api.Shared.Requests;
using TalentScout.Data.Entities;
using TalentScout.Data.ReadModels;
using TalentScout.Data.Repositories;

namespace TalentScout.Api.Features.Administration.Handlers;

public sealed class GetAdminActionsHandler(IAdministrationRepository administration, IValidator<PaginationRequest> validator)
{
    public async Task<Result<List<AdminActionRecord>>> HandleAsync(PaginationRequest request, CancellationToken ct)
    {
        var validation = await validator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return Result<List<AdminActionRecord>>.Invalid(validation.AsErrors());

        return Result<List<AdminActionRecord>>.Success(
            await administration.GetActionsAsync(null, (request.Page - 1) * request.PageSize, request.PageSize, ct));
    }
}