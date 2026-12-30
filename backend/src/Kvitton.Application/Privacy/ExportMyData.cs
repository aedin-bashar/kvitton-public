using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Privacy;

public sealed record ExportMyData(Guid UserId) : IRequest<Result<MyDataArchive>>;

public sealed record MyDataArchive(string FileName, byte[] Bytes);
