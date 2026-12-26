
using DashboardApi.Data;
using DashboardApi.Data.Models;
using DashboardApi.DTOs.Email;
using MailKit;
using MailKit.Net.Imap;
using MailKit.Net.Pop3;
using MailKit.Search;
using MailKit.Security;
using Microsoft.EntityFrameworkCore;
using MimeKit;
using MimeKit.Utils;
using Newtonsoft.Json;
using System.Text.RegularExpressions;

namespace DashboardApi.Services
{
    public class EmailService
    {
        private readonly IServiceScopeFactory _scopeFactory;

        public EmailService(IServiceScopeFactory scopeFactory)
        {
            _scopeFactory = scopeFactory;
        }

        public async Task<object> GetUnreadEmailsAsync(int dashboardId)
        {
            EmailConfigDto? config = null;

            using (var scope = _scopeFactory.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var integration = await db.Integrations.AsNoTracking()
                    .FirstOrDefaultAsync(i => i.DashboardId == dashboardId && i.Type == "Email");

                if (integration == null || string.IsNullOrEmpty(integration.ConfigJson))
                    return new { notConfigured = true };

                try { config = JsonConvert.DeserializeObject<EmailConfigDto>(integration.ConfigJson); }
                catch { return new { notConfigured = true }; }
            }

            if (config == null || string.IsNullOrEmpty(config.Host))
                return new { notConfigured = true };

            var senderRx = TryCreateRegex(config.ExcludeSenderRegex);
            var subjectRx = TryCreateRegex(config.ExcludeSubjectRegex);

            if (string.Equals(config.Protocol, "POP3", StringComparison.OrdinalIgnoreCase))
            {
                return await FetchPop3Async(dashboardId, config, senderRx, subjectRx);
            }

            return await FetchImapAsync(config, senderRx, subjectRx);
        }

        private async Task<object> FetchImapAsync(EmailConfigDto config, Regex? senderRx, Regex? subjectRx)
        {
            using var client = new ImapClient();
            try
            {
                client.Timeout = 10000;
                if (config.AllowSelfSigned)
                {
                    client.ServerCertificateValidationCallback = (s, c, h, e) => true;
                }

                await client.ConnectAsync(config.Host, config.Port, config.UseSsl);

                await client.AuthenticateAsync(config.Username, config.Password);

                IMailFolder folder = client.Inbox;
                if (!string.IsNullOrWhiteSpace(config.Mailbox) &&
                    !config.Mailbox.Equals("INBOX", StringComparison.OrdinalIgnoreCase))
                {
                    try { folder = await client.GetFolderAsync(config.Mailbox); }
                    catch { folder = client.Inbox; }
                }

                await folder.OpenAsync(FolderAccess.ReadOnly);

                var uids = await folder.SearchAsync(SearchQuery.NotSeen);
                var limit = config.Pop3FetchLimit > 0 ? config.Pop3FetchLimit : 10;
                var candidateUids = uids.OrderByDescending(u => u).Take(Math.Max(limit * 4, 40)).ToList();

                var result = new List<EmailMessageDto>();
                var summaries = await folder.FetchAsync(candidateUids, MessageSummaryItems.Envelope | MessageSummaryItems.InternalDate);

                foreach (var summary in summaries.OrderByDescending(s => s.UniqueId))
                {
                    var from = summary.Envelope.From.Count > 0
                        ? summary.Envelope.From[0].Name ?? summary.Envelope.From[0].ToString()
                        : "Unknown";
                    var subject = summary.Envelope.Subject ?? "(No Subject)";

                    if (IsFilteredOut(from, subject, senderRx, subjectRx))
                        continue;

                    result.Add(new EmailMessageDto(
                        Id: summary.UniqueId.ToString(),
                        From: from,
                        Subject: subject,
                        Date: summary.InternalDate?.UtcDateTime ?? DateTime.UtcNow,
                        IsNew: true,
                        MessageId: summary.Envelope.MessageId,
                        Protocol: "IMAP"
                    ));

                    if (result.Count >= limit)
                        break;
                }

                await client.DisconnectAsync(true);
                return result.OrderByDescending(x => x.Date).ToList();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[Email IMAP] Error: {ex.Message}");
                return new { error = ex.Message };
            }
        }

        private async Task<object> FetchPop3Async(int dashboardId, EmailConfigDto config, Regex? senderRx, Regex? subjectRx)
        {
            using var client = new Pop3Client();

            try
            {
                client.Timeout = 12000;
                if (config.AllowSelfSigned)
                {
                    client.ServerCertificateValidationCallback = (s, c, h, e) => true;
                    client.CheckCertificateRevocation = false;
                }

                var socketOptions = config.UseStartTls
                    ? SecureSocketOptions.StartTlsWhenAvailable
                    : (config.UseSsl ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.None);

                await client.ConnectAsync(config.Host, config.Port, socketOptions);

                client.Capabilities &= ~Pop3Capabilities.Apop;
                client.AuthenticationMechanisms.Clear();

                await client.AuthenticateAsync(config.Username, config.Password);
                HashSet<string> seenUids;
                using (var scope = _scopeFactory.CreateScope())
                {
                    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

                    var retentionDays = config.Pop3SeenRetentionDays > 0 ? config.Pop3SeenRetentionDays : 30;
                    var cutoff = DateTime.UtcNow.AddDays(-retentionDays);

                    var expired = await db.Pop3SeenMessages
                        .Where(x => x.DashboardId == dashboardId && x.SeenAtUtc < cutoff)
                        .ToListAsync();

                    if (expired.Any())
                    {
                        db.Pop3SeenMessages.RemoveRange(expired);
                        await db.SaveChangesAsync();
                    }

                    seenUids = (await db.Pop3SeenMessages
                        .AsNoTracking()
                        .Where(x => x.DashboardId == dashboardId)
                        .Select(x => x.MessageUid)
                        .ToListAsync()).ToHashSet();
                }

                int limit = config.Pop3FetchLimit > 0 ? config.Pop3FetchLimit : 15;
                int maxScan = Math.Max(limit * 6, 120);
                int scanned = 0;
                bool supportsUidl = client.Capabilities.HasFlag(Pop3Capabilities.UIDL);

                var result = new List<EmailMessageDto>();

                for (int i = client.Count - 1; i >= 0 && result.Count < limit && scanned < maxScan; i--)
                {
                    scanned++;

                    string? uid = null;
                    if (supportsUidl)
                    {
                        try { uid = await client.GetMessageUidAsync(i); }
                        catch { uid = null; }
                    }

                    if (!string.IsNullOrEmpty(uid) && seenUids.Contains(uid))
                        continue;

                    var headers = await client.GetMessageHeadersAsync(i);

                    var messageId = headers[HeaderId.MessageId];
                    var rawDate = headers[HeaderId.Date];
                    var subject = headers[HeaderId.Subject] ?? "(No Subject)";

                    var rawFrom = headers[HeaderId.From];
                    string from = "Unknown";
                    if (!string.IsNullOrWhiteSpace(rawFrom))
                    {
                        if (InternetAddressList.TryParse(rawFrom, out var addrList) && addrList.Count > 0)
                        {
                            from = addrList[0].Name ?? addrList[0].ToString();
                        }
                        else
                        {
                            from = rawFrom;
                        }
                    }

                    if (string.IsNullOrEmpty(uid))
                    {
                        uid = !string.IsNullOrWhiteSpace(messageId)
                            ? messageId
                            : $"pop3_{rawDate}_{subject}_{from}".GetHashCode().ToString();

                        if (seenUids.Contains(uid))
                            continue;
                    }

                    // Фильтрованные письма полностью игнорируются и не тратят лимит отбора
                    if (IsFilteredOut(from, subject, senderRx, subjectRx))
                        continue;

                    DateTime dateUtc = DateTime.UtcNow;
                    if (!string.IsNullOrWhiteSpace(rawDate) && DateUtils.TryParse(rawDate, out var parsedDate))
                    {
                        dateUtc = parsedDate.UtcDateTime;
                    }

                    result.Add(new EmailMessageDto(
                        Id: uid,
                        From: from,
                        Subject: subject,
                        Date: dateUtc,
                        IsNew: true,
                        MessageId: messageId,
                        Protocol: "POP3"
                    ));
                }

                await client.DisconnectAsync(true);
                return result.OrderByDescending(x => x.Date).ToList();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[Email POP3] Error: {ex.Message}");
                return new { error = ex.Message };
            }
        }

        public async Task MarkPop3SeenAsync(int dashboardId, string uid)
        {
            if (string.IsNullOrWhiteSpace(uid)) return;

            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var existing = await db.Pop3SeenMessages
                .FirstOrDefaultAsync(x => x.DashboardId == dashboardId && x.MessageUid == uid);

            if (existing == null)
            {
                db.Pop3SeenMessages.Add(new Pop3SeenMessage
                {
                    DashboardId = dashboardId,
                    MessageUid = uid,
                    SeenAtUtc = DateTime.UtcNow
                });
            }
            else
            {
                existing.SeenAtUtc = DateTime.UtcNow;
            }

            await db.SaveChangesAsync();
        }

        private static Regex? TryCreateRegex(string? pattern)
        {
            if (string.IsNullOrWhiteSpace(pattern)) return null;
            try
            {
                return new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromMilliseconds(200));
            }
            catch
            {
                return null;
            }
        }

        private static bool IsFilteredOut(string from, string subject, Regex? senderRx, Regex? subjectRx)
        {
            try
            {
                if (senderRx != null && senderRx.IsMatch(from)) return true;
                if (subjectRx != null && subjectRx.IsMatch(subject)) return true;
            }
            catch
            {
                // Timeout или ошибка regex — не скрываем письмо
            }
            return false;
        }
    }
}