using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Moq;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MyDmc.Api.Controllers;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Services;
using Xunit;

namespace MyDmc.Api.Tests
{
    public class ToursControllersTests
    {
        private MyDmcDbContext GetInMemoryDbContext()
        {
            var options = new DbContextOptionsBuilder<MyDmcDbContext>()
                .UseInMemoryDatabase(databaseName: System.Guid.NewGuid().ToString())
                .Options;

            return new MyDmcDbContext(options);
        }

        [Fact]
        [Trait("Suite", "CurrentSprintApi")]
        public async Task Test_PBI12_GetTours_ReturnsEmpty()
        {
            var context = GetInMemoryDbContext();
            var mockStorage = new Mock<IStorageService>();
            var controller = new ToursController(context, mockStorage.Object);

            var result = await controller.GetTours(null) as OkObjectResult;
            Assert.NotNull(result);
            var tours = Assert.IsAssignableFrom<IEnumerable>(result.Value);
            Assert.Empty(tours);
        }

        [Fact]
        [Trait("Suite", "CurrentSprintApi")]
        public async Task Test_PBI12_PostTour_ReturnsSuccess()
        {
            var context = GetInMemoryDbContext();
            var mockStorage = new Mock<IStorageService>();
            
            var proj = new Project { Id = 1, ClientId = 1, ProjectCode = "P1" };
            context.Projects.Add(proj);
            await context.SaveChangesAsync();

            var controller = new ToursController(context, mockStorage.Object);
            var tour = new Tour { ProjectId = 1, TourCode = "T001", Destination = "Sprint Tour", Pax = 20 };

            var result = await controller.PostTour(tour);

            var actionResult = Assert.IsType<CreatedAtActionResult>(result.Result);
            var returnedTour = Assert.IsType<Tour>(actionResult.Value);
            Assert.Equal("Sprint Tour", returnedTour.Destination);
            mockStorage.Verify(s => s.EnsureTourFoldersAsync("P1", "T001"), Times.Once);
        }

        [Fact]
        [Trait("Suite", "ApiRegression")]
        public async Task Test_PBI12_GetTourById_NotFound_Returns404()
        {
            var context = GetInMemoryDbContext();
            var mockStorage = new Mock<IStorageService>();
            var controller = new ToursController(context, mockStorage.Object);

            var result = await controller.GetTour(999);

            Assert.IsType<NotFoundResult>(result.Result);
        }

        [Fact]
        [Trait("Suite", "CurrentSprintApi")]
        public async Task Test_Issue91_GetTours_FiltersArchivedCompletedAndCancelledToursByAge()
        {
            var context = GetInMemoryDbContext();
            var mockStorage = new Mock<IStorageService>();

            var client = new Client { Id = 1, Name = "Retention Test Client" };
            context.Clients.Add(client);
            var project = new Project { Id = 10, ClientId = 1, ProjectCode = "PRJ-RET" };
            context.Projects.Add(project);
            context.TourStatuses.AddRange(
                new TourStatus { Id = 1, Name = "Draft", OrderIndex = 1 },
                new TourStatus { Id = 5, Name = "Completed", OrderIndex = 5 },
                new TourStatus { Id = 6, Name = "Cancelled", OrderIndex = 6 }
            );

            var now = DateTime.UtcNow;
            context.Tours.AddRange(
                new Tour { Id = 101, ProjectId = 10, TourCode = "DRAFT-OLD", Destination = "Prague", TourStatusId = 1, ArrivalDate = now.AddDays(-90), EndDate = now.AddDays(-83) },
                new Tour { Id = 102, ProjectId = 10, TourCode = "CMP-RECENT", Destination = "Vienna", TourStatusId = 5, ArrivalDate = now.AddDays(-14), EndDate = now.AddDays(-7) },
                new Tour { Id = 103, ProjectId = 10, TourCode = "CMP-ARCHIVED", Destination = "Budapest", TourStatusId = 5, ArrivalDate = now.AddDays(-60), EndDate = now.AddDays(-53) },
                new Tour { Id = 104, ProjectId = 10, TourCode = "CXL-ARCHIVED", Destination = "Berlin", TourStatusId = 6, ArrivalDate = now.AddDays(-45), EndDate = now.AddDays(-40) }
            );
            await context.SaveChangesAsync();

            var controller = new ToursController(context, mockStorage.Object)
            {
                ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
            };

            // 1. includeArchived=false excludes only Completed/Cancelled older than 30 days
            var activeResult = await controller.GetTours(null, includeArchived: false, maxCompletedAgeDays: 30) as OkObjectResult;
            Assert.NotNull(activeResult);
            var activeList = ((IEnumerable)activeResult.Value!).Cast<object>().ToList();
            Assert.Equal(2, activeList.Count); // DRAFT-OLD + CMP-RECENT
            Assert.Equal("2", controller.Response.Headers["X-Archived-Count"].ToString());
            Assert.Equal("1", controller.Response.Headers["X-Archived-Completed-Count"].ToString());
            Assert.Equal("1", controller.Response.Headers["X-Archived-Cancelled-Count"].ToString());
            Assert.Equal("30", controller.Response.Headers["X-Archive-Cutoff-Days"].ToString());

            // 2. includeArchived=true (default backwards-compatible) returns all 4 tours
            var allResult = await controller.GetTours(null, includeArchived: true, maxCompletedAgeDays: 30) as OkObjectResult;
            Assert.NotNull(allResult);
            var allList = ((IEnumerable)allResult.Value!).Cast<object>().ToList();
            Assert.Equal(4, allList.Count);
        }
    }
}
