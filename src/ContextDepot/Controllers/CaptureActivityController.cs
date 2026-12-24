using ContextDepot.Application.ActivityRecords;
using ContextDepot.Application.ActivityRecords.Dtos;
using Microsoft.AspNetCore.Mvc;

namespace ContextDepot.Controllers;

/// <summary>在受信管理端查询捕获结果，不读取会话原文。</summary>
[ApiController]
[Route("api/activity/capture-sessions")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(400)]
[ProducesResponseType<ProblemDetails>(403)]
[ProducesResponseType<ProblemDetails>(404)]
[ProducesResponseType<ProblemDetails>(503)]
public sealed class CaptureActivityController(CaptureActivityAppService service) : ControllerBase
{
    /// <summary>查询一次捕获调用的实时进度或长期保留的脱敏结论。</summary>
    /// <param name="traceId">32 位小写十六进制追踪标识。</param>
    /// <param name="spanId">16 位小写十六进制调用标识。</param>
    /// <param name="ct">请求取消信号。</param>
    /// <returns>当前权限范围内的结果，时间使用 UTC。</returns>
    /// <response code="200">查询成功。关闭或不可用时不返回受限内容。</response>
    /// <response code="400">请求参数无效。</response>
    /// <response code="403">需要同站管理访问。</response>
    /// <response code="404">调用或定位引用不可用。</response>
    /// <response code="503">数据库暂时不可用。</response>
    [HttpGet("/api/agent-calls/{traceId}/{spanId}/capture")]
    [ProducesResponseType<CaptureActivityDetail>(200)]
    public Task<CaptureActivityDetail> CallAsync(string traceId, string spanId, CancellationToken ct) =>
        service.CallAsync(traceId, spanId, ct);

    /// <summary>按本地接纳日期、密钥、来源和结果查询可见会话。</summary>
    /// <param name="query">筛选或短期定位参数。</param>
    /// <param name="ct">请求取消信号。</param>
    /// <returns>当前权限范围内的结果，时间使用 UTC。</returns>
    /// <response code="200">查询成功。关闭或不可用时不返回受限内容。</response>
    /// <response code="400">请求参数无效。</response>
    /// <response code="403">需要同站管理访问。</response>
    /// <response code="404">调用或定位引用不可用。</response>
    /// <response code="503">数据库暂时不可用。</response>
    [HttpGet]
    [ProducesResponseType<CaptureActivityPage<CaptureSessionView>>(200)]
    public Task<CaptureActivityPage<CaptureSessionView>> SessionsAsync([FromQuery] CaptureSessionQuery query, CancellationToken ct) =>
        service.SessionsAsync(query, ct);

    /// <summary>读取会话回合，可定位到指定回合所在页。</summary>
    /// <param name="query">筛选或短期定位参数。</param>
    /// <param name="ct">请求取消信号。</param>
    /// <returns>当前权限范围内的结果，时间使用 UTC。</returns>
    /// <response code="200">查询成功。关闭或不可用时不返回受限内容。</response>
    /// <response code="400">请求参数无效。</response>
    /// <response code="403">需要同站管理访问。</response>
    /// <response code="404">调用或定位引用不可用。</response>
    /// <response code="503">数据库暂时不可用。</response>
    [HttpPost("turns")]
    [ProducesResponseType<CaptureActivityPage<CaptureTurnView>>(200)]
    public Task<CaptureActivityPage<CaptureTurnView>> TurnsAsync([FromBody] CaptureTurnsQuery query, CancellationToken ct) =>
        service.TurnsAsync(query, ct);

    /// <summary>读取单个回合及候选结果。</summary>
    /// <param name="query">筛选或短期定位参数。</param>
    /// <param name="ct">请求取消信号。</param>
    /// <returns>当前权限范围内的结果，时间使用 UTC。</returns>
    /// <response code="200">查询成功。关闭或不可用时不返回受限内容。</response>
    /// <response code="400">请求参数无效。</response>
    /// <response code="403">需要同站管理访问。</response>
    /// <response code="404">调用或定位引用不可用。</response>
    /// <response code="503">数据库暂时不可用。</response>
    [HttpPost("turn")]
    [ProducesResponseType<CaptureActivityDetail>(200)]
    public Task<CaptureActivityDetail> TurnAsync([FromBody] CaptureTurnQuery query, CancellationToken ct) =>
        service.TurnAsync(query, ct);
}
