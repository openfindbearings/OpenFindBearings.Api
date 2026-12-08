using MediatR;
using OpenFindBearings.Application.Behaviors;
using OpenFindBearings.Application.DTOs;

namespace OpenFindBearings.Application.Queries.Mobile.CheckVersion
{
    /// <summary>
    /// 版本检查查询
    /// </summary>
    public record CheckVersionQuery : IRequest<VersionCheckResult>, IQuery
    {
        public string CurrentVersion { get; init; } = string.Empty;
        public string Platform { get; init; } = string.Empty;

        /// <summary>
        /// 更新通道：stable（默认）/ beta。
        /// 改动说明（2026-12-08 预览体验计划）：beta 通道优先读取 Mobile.AppVersion.Beta，
        /// 未配置时回落稳定版；最低版本/强制更新/下载地址仍取稳定版键，测试版不参与强制更新。
        /// </summary>
        public string Channel { get; init; } = "stable";
    }
}
