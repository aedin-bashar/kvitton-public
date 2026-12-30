using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Admin;

public sealed record GetAdminHealth : IRequest<Result<AdminHealthView>>;

public sealed record AdminHealthView(
    DateTimeOffset GeneratedAtUtc,
    DateTimeOffset StartedAtUtc,
    TimeSpan Uptime,
    AdminHealthDatabase Database,
    IReadOnlyList<AdminDashboardWorker> Workers,
    AdminHealthMigrations Migrations,
    AdminHealthAnalysisProvider AnalysisProvider);
