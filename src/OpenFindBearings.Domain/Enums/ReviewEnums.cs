using System.ComponentModel;

namespace OpenFindBearings.Domain.Enums
{
    /// <summary>
    /// 评价方向（v1.0.0 评价系统）：同一张表用方向区分评价人角色，
    /// 为将来"商家评买家"预留，避免两套结构。
    /// </summary>
    public enum ReviewDirection
    {
        /// <summary>买家评商家</summary>
        BuyerToMerchant = 1,

        /// <summary>商家评买家（本期不写入）</summary>
        MerchantToBuyer = 2
    }

    /// <summary>
    /// 评价状态（v1.0.0 评价系统）：内容安全状态机。
    /// 商家评分聚合只统计 Published。
    /// </summary>
    public enum ReviewStatus
    {
        /// <summary>待审（机审命中中危词或 manual 模式）</summary>
        Pending = 1,

        /// <summary>已发布（公开展示）</summary>
        Published = 2,

        /// <summary>已驳回（仅提交者可见，含原因）</summary>
        Rejected = 3,

        /// <summary>已隐藏（从公开展示移除，管理端可见）</summary>
        Hidden = 4,

        /// <summary>已删除（软删，保留审计）</summary>
        Removed = 5
    }

    /// <summary>
    /// 举报处理状态（v1.0.0 评价系统）
    /// </summary>
    public enum ReviewReportStatus
    {
        /// <summary>待处理</summary>
        Pending = 1,

        /// <summary>已处理，举报成立</summary>
        Upheld = 2,

        /// <summary>已处理，举报不成立</summary>
        Dismissed = 3
    }

    /// <summary>
    /// 举报原因类型（v1.0.0 评价系统）
    /// </summary>
    public enum ReviewReportReasonType
    {
        /// <summary>虚假评价</summary>
        Fake = 1,

        /// <summary>辱骂攻击</summary>
        Abuse = 2,

        /// <summary>广告引流</summary>
        Advertising = 3,

        /// <summary>侵权</summary>
        Infringement = 4,

        /// <summary>其他</summary>
        Other = 5
    }

    /// <summary>
    /// 敏感词级别（v1.0.0 评价系统）：决定命中后的处置方式。
    /// </summary>
    public enum SensitiveWordLevel
    {
        /// <summary>高危：拒绝提交（涉政、暴恐、色情、违禁、赌博诈骗）</summary>
        High = 1,

        /// <summary>中危：转待审（辱骂、广告、引流）</summary>
        Medium = 2,

        /// <summary>低危：转待审或自动清洗（异常符号、重复字符）</summary>
        Low = 3
    }
}