using System.Runtime.CompilerServices;

// 测试项目需要访问 CreditReleaseRetryQueue 的 internal 调度成员以确定性验证重试退避
[assembly: InternalsVisibleTo("GalGame.GalGameService.Tests")]
