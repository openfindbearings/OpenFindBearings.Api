using MediatR;
using OpenFindBearings.Application.Behaviors;

namespace OpenFindBearings.Application.Commands.Users.SetMyGridKeys
{
    /// <summary>
    /// 保存我的页快捷卡片（v1.59.33）：最多 7 个功能键，空列表表示清空（我的页只留「全部功能」）。
    /// 服务端不校验 key 是否属于当前菜单——功能会随版本增删，未知 key 由前端过滤，
    /// 避免每加一个功能都要改后端。
    /// </summary>
    /// <param name="UserId">当前用户</param>
    /// <param name="Keys">功能键列表（保持用户选择顺序）</param>
    /// <returns>规范化后的功能键列表（去重、去空白、保序）</returns>
    public record SetMyGridKeysCommand(Guid UserId, List<string> Keys) : IRequest<List<string>>, ICommand;
}