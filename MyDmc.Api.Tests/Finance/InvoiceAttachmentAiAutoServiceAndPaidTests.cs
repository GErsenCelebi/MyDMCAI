using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Services.Finance;
using MyDmc.Common.Security;
using Xunit;

namespace MyDmc.Api.Tests.Finance
{
    public class InvoiceAttachmentAiAutoServiceAndPaidTests
    {
        private static (MyDmcDbContext Db, InvoiceAttachmentAiProcessor Proc) CreateHarness()
        {
            var tCtx = new TenantContext();
            tCtx.SetTenant(10, "ai-inv", "AI Inv DMC", "Test", true, false);
            var db = new MyDmcDbContext(
                new DbContextOptionsBuilder<MyDmcDbContext>()
                    .UseInMemoryDatabase("M12AI_" + Guid.NewGuid().ToString("N"))
                    .Options,
                null,
                tCtx);

            db.ServiceCategories.AddRange(
                new ServiceCategory { Id = 1, TenantId = 10, Name = "Hotel", IsCost = true },
                new ServiceCategory { Id = 2, TenantId = 10, Name = "Transport", IsCost = true },
                new ServiceCategory { Id = 6, TenantId = 10, Name = "Excursion", IsCost = true });
            db.Tours.Add(new Tour
            {
                Id = 700, TenantId = 10, TourCode = "AI-700", Destination = "Prague",
                ArrivalDate = new DateTime(2027, 7, 1), EndDate = new DateTime(2027, 7, 5), Pax = 25
            });
            db.SaveChanges();

            var matcher = new InvoiceExpenseMatcherService(db);
            return (db, new InvoiceAttachmentAiProcessor(db, matcher));
        }

        [Fact]
        public async Task TestA_Missing_Service_Invoice_Auto_Creates_Categorized_Expense_And_Marks_Paid()
        {
            var (db, proc) = CreateHarness();
            var tmp = Path.Combine(Path.GetTempPath(), $"inv_bus_{Guid.NewGuid():N}.txt");
            await File.WriteAllTextAsync(tmp, "Supplier: Bohemia Coach Lines\nInvoice No: BCL-2027-99\nVAT: CZ12345678\nDescription: Airport Bus Transfer\nTotal: EUR 650.00");

            try
            {
                var att = new TourAttachment { Id = 1, TenantId = 10, TourId = 700, FileName = Path.GetFileName(tmp), FilePath = tmp };
                var actor = new FinanceActorInfo(1, "Admin", "admin@example.com", "Administrator");

                var res = await proc.ProcessAttachmentAsync(10, 700, att, tmp, new ProcessInvoiceAttachmentOptions(MarkAsPaid: true, LearnAlias: true), actor);

                Assert.NotNull(res);
                Assert.Equal("AUTO_CREATED_SERVICE", res!.ResolutionAction);
                Assert.Equal("Transport", res.ServiceCategoryName);
                Assert.Equal(650m, res.ExtractedAmount);
                Assert.True(res.IsPaid);
                Assert.True(res.IsFinanciallyDone);

                var createdSvc = await db.TourServices.FindAsync(res.TourServiceId);
                Assert.NotNull(createdSvc);
                Assert.Equal("AiInvoiceAttachment", createdSvc!.SourceType);
                Assert.True(createdSvc.IsPaid);
                Assert.Equal("Done", createdSvc.FinancialCloseStatus);

                // Undo reverses cleanly
                var undo = await proc.UndoResolutionAsync(10, 700, att.Id, actor);
                Assert.True(undo.Success);
                Assert.Empty(await db.TourServices.Where(s => s.TourId == 700).ToListAsync());
            }
            finally
            {
                try { File.Delete(tmp); } catch { }
            }
        }

        [Fact]
        public async Task TestB_Existing_Service_Match_Creates_Zero_Duplicates_And_Marks_All_Paid_Done()
        {
            var (db, proc) = CreateHarness();
            var existingSvc = new TourService
            {
                Id = 7001, TenantId = 10, TourId = 700, ServiceCategoryId = 6,
                Description = "Folklore Dinner Show", TotalAmount = 1400m, IsRevenue = false, FinancialCloseStatus = "Open"
            };
            db.TourServices.Add(existingSvc);
            db.CashflowMilestones.Add(new CashflowMilestone
            {
                TenantId = 10, TourId = 700, LinkedTourServiceId = 7001,
                Direction = CashflowDirection.Outflow, Title = "Folklore Deposit", Amount = 1400m, IsSettled = false
            });
            await db.SaveChangesAsync();

            var tmp = Path.Combine(Path.GetTempPath(), $"inv_folk_{Guid.NewGuid():N}.txt");
            await File.WriteAllTextAsync(tmp, "Supplier: Folklore Dinner Show s.r.o.\nInvoice No: FG-2027-44\nTotal: EUR 1440.00");

            try
            {
                var att = new TourAttachment { Id = 2, TenantId = 10, TourId = 700, FileName = Path.GetFileName(tmp), FilePath = tmp };
                var actor = new FinanceActorInfo(2, "Deniz", "deniz@example.com", "Manager");

                var res = await proc.ProcessAttachmentAsync(10, 700, att, tmp, new ProcessInvoiceAttachmentOptions(MarkAsPaid: true, LearnAlias: true), actor);

                Assert.NotNull(res);
                Assert.Equal("MATCHED_EXISTING", res!.ResolutionAction);
                Assert.Equal(1, await db.TourServices.CountAsync(s => s.TourId == 700)); // zero duplicates!
                Assert.True((await db.TourServices.FindAsync(7001))!.IsPaid);
                Assert.Equal("Done", (await db.TourServices.FindAsync(7001))!.FinancialCloseStatus);
                Assert.True((await db.CashflowMilestones.FirstAsync(m => m.LinkedTourServiceId == 7001)).IsSettled);
            }
            finally
            {
                try { File.Delete(tmp); } catch { }
            }
        }
    }
}
