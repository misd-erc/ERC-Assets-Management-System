using API.Attributes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PortalAPI.Attributes;
using PortalCommon.Constants;
using PortalDB.Entities.ASSET.Booking;
using PortalDB.Entities.ASSET.PTA;
using PortalDB.Entities.ASSET.Supply;
using PortalDB.Models.QueryParams.Booking;
using PortalDB.Models.QueryParams.Universal;
using PortalDB.Models.ResponseModels.Booking;
using PortalDB.Models.Responses;
using PortalDB.Services;
using PortalTools.Composition;
using PortalTools.Services;
using System;

namespace API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class BookingController : ControllerBase
    {
        private readonly DbContextOptions<PortalDbContext> _options;
        private readonly IPortalGetTools _getTools;
        private readonly IPortalEditTools _editTools;

        public BookingController(DbContextOptions<PortalDbContext> options,
            IPortalGetTools getTools,
            IPortalEditTools editTools)
        {
            _options = options;
            _getTools = getTools;
            _editTools = editTools;
        }

        private async Task<string> ResolveBookingGroupAsync(TblAssetBookingItem item, PortalDbContext context, decimal? unitCost = null)
        {
            if (item.TransferGroup != null || item.Status != TblAssetBookingItem.STATUS_PENDING)
                return item.EffectiveGroup(null);

            long? sourceItemTypeId = item.DeliveryRecordItemId.HasValue
                ? await context.TblDeliveryRecordItems
                    .AsNoTracking()
                    .Where(x => x.Id == item.DeliveryRecordItemId.Value && !x.IsDeleted)
                    .Select(x => x.ItemTypeId)
                    .FirstOrDefaultAsync()
                : null;

            return item.EffectiveGroup(sourceItemTypeId, unitCost);
        }

        private async Task<Dictionary<long, string>> ResolveBookingGroupsAsync(
            IEnumerable<TblAssetBookingItem> items,
            PortalDbContext context)
        {
            var itemList = items.ToList();
            var sourceItemIds = itemList
                .Where(x => x.DeliveryRecordItemId.HasValue)
                .Select(x => x.DeliveryRecordItemId!.Value)
                .Distinct()
                .ToList();

            var sourceItemTypes = sourceItemIds.Count == 0
                ? new Dictionary<long, long?>()
                : await context.TblDeliveryRecordItems
                    .AsNoTracking()
                    .Where(x => sourceItemIds.Contains(x.Id) && !x.IsDeleted)
                    .ToDictionaryAsync(x => x.Id, x => x.ItemTypeId);

            return itemList.ToDictionary(
                x => x.Id,
                x => x.EffectiveGroup(
                    x.DeliveryRecordItemId.HasValue && sourceItemTypes.TryGetValue(x.DeliveryRecordItemId.Value, out long? itemTypeId)
                        ? itemTypeId
                        : null));
        }

        private async Task<BookingItemResponseModel> ToResponseModelAsync(
            TblAssetBookingItem item,
            PortalDbContext context,
            string? resolvedGroup = null)
        {
            var iar = item.SupplyIARId.HasValue ? await _getTools.Supply.GetTblSupplyIARAsync(item.SupplyIARId, context) : null;
            var deliveryRecord = item.DeliveryRecordId.HasValue ? await _getTools.Supply.GetTblDeliveryRecordAsync(item.DeliveryRecordId, context) : null;
            string group = resolvedGroup ?? await ResolveBookingGroupAsync(item, context);
            var category = await _getTools.PTA.GetTblPTACategoryAsync(item.CategoryId, context);
            bool categoryMatches = item.TransferGroup == null || category?.Module == group;

            return new BookingItemResponseModel
            {
                Id = item.Id,
                Group = group,
                IsTransferred = item.TransferGroup != null,
                Status = item.Status,
                SupplyIARId = item.SupplyIARId,
                IARNumber = iar?.IARNumber,
                DeliveryRecordId = item.DeliveryRecordId,
                DRNumber = deliveryRecord?.DRNumber,
                UnitSequence = item.UnitSequence,
                Category = categoryMatches ? category : null,
                CategoryId = categoryMatches ? item.CategoryId : null,
                Code = item.Code ?? string.Empty,
                Description = item.Description ?? string.Empty,
                Specification = item.Specification,
                MeasurementUnit = await _getTools.Supply.GetTblSupplyUnitAsync(item.MeasurementUnitId, context),
                MeasurementUnitId = item.MeasurementUnitId,
                Quantity = item.Quantity,
                UnitCost = item.UnitCost,
                ReorderPoint = item.ReorderPoint,
                StorageLocation = await _getTools.Supply.GetTblSupplyStorageLocationAsync(item.StorageLocationId, context),
                StorageLocationId = item.StorageLocationId,
                Vendor = await _getTools.Supply.GetTblSupplyVendorAsync(item.VendorId, context),
                VendorId = item.VendorId,
                SuggestedPropertyNumber = item.SuggestedPropertyNumber,
                DeliveryDate = item.DeliveryDate,
                BookedAt = item.BookedAt,
                FinalizedSupplyItemId = item.FinalizedSupplyItemId,
                FinalizedPTAId = item.FinalizedPTAId,
                CreatedAt = item.CreatedAt
            };
        }

        #region GET
        [HttpGet("pending/list")]
        [ValidateSessionToken]
        [ValidateModelRequiredFields]
        public async Task<IActionResult> GetPendingBookingItems([FromQuery] GetBookingItemsQueryParams model)
        {
            await using var context = new PortalDbContext(_options);

            try
            {
                // Do not filter by the stored snapshot group. Resolve each row from its
                // delivery line first so PPE and SE lines in one IAR stay separated.
                var query = _getTools.Booking.GetTblAssetBookingItems(context);
                if (!string.IsNullOrWhiteSpace(model.Status))
                    query = query.Where(x => x.Status == model.Status);

                var allItems = await query.OrderBy(x => x.CreatedAt).ToListAsync();
                var resolvedGroups = await ResolveBookingGroupsAsync(allItems, context);
                var items = allItems
                    .Where(item => string.Equals(resolvedGroups[item.Id], model.Group, StringComparison.OrdinalIgnoreCase))
                    .ToList();

                if (!string.IsNullOrWhiteSpace(model.SearchString))
                {
                    string searchLower = model.SearchString.Trim().ToLowerInvariant();
                    items = items.Where(x =>
                        (x.Code ?? "").ToLowerInvariant().Contains(searchLower) ||
                        (x.Description ?? "").ToLowerInvariant().Contains(searchLower)).ToList();
                }

                int totalCount = items.Count;
                var page = items
                    .Skip((model.PageNumber - 1) * model.PageSize)
                    .Take(model.PageSize)
                    .ToList();

                var responses = new List<BookingItemResponseModel>();
                foreach (var item in page)
                    responses.Add(await ToResponseModelAsync(item, context, resolvedGroups[item.Id]));

                return Ok(ApiResponse<BookingItemResponseModel>.OkPaginated(responses, model.PageNumber, model.PageSize, totalCount));
            }
            catch (Exception ex)
            {
                await ErrorTool.ErrorLogAsync(new PortalDbContext(_options), ex, nameof(BookingController));
                return StatusCode(ApiStatusCode.InternalServerError, ApiResponse<object>.Fail(ErrorCodes.SERVER_ERROR, "An error occurred while processing your request."));
            }
        }

        [HttpGet("pending/{id}")]
        [ValidateSessionToken]
        [ValidateModelRequiredFields]
        public async Task<IActionResult> GetPendingBookingItem([FromQuery] SoloQueryParams model, [FromRoute] long id)
        {
            await using var context = new PortalDbContext(_options);

            try
            {
                TblAssetBookingItem? item = await _getTools.Booking.GetTblAssetBookingItemAsync(id, context);

                if (item == null)
                    return NotFound(ApiResponse<object>.NotFound("Booking item not found."));

                return Ok(ApiResponse<BookingItemResponseModel>.Ok(await ToResponseModelAsync(item, context)));
            }
            catch (Exception ex)
            {
                await ErrorTool.ErrorLogAsync(new PortalDbContext(_options), ex, nameof(BookingController));
                return StatusCode(ApiStatusCode.InternalServerError, ApiResponse<object>.Fail(ErrorCodes.SERVER_ERROR, "An error occurred while processing your request."));
            }
        }

        [HttpGet("pending/statistics")]
        [ValidateSessionToken]
        [ValidateModelRequiredFields]
        public async Task<IActionResult> GetPendingBookingStatistics([FromQuery] SoloQueryParams model)
        {
            await using var context = new PortalDbContext(_options);

            try
            {
                var pendingItems = await _getTools.Booking.GetTblAssetBookingItems(context)
                    .Where(x => x.Status == TblAssetBookingItem.STATUS_PENDING)
                    .ToListAsync();

                var pendingGroups = await ResolveBookingGroupsAsync(pendingItems, context);

                var statistics = new
                {
                    PendingSupply = pendingItems.Count(x => pendingGroups[x.Id] == TblAssetBookingItem.GROUP_SUPPLY),
                    PendingPPE = pendingItems.Count(x => pendingGroups[x.Id] == TblAssetBookingItem.GROUP_PPE),
                    PendingSE = pendingItems.Count(x => pendingGroups[x.Id] == TblAssetBookingItem.GROUP_SE),
                    TotalPending = pendingItems.Count
                };

                return Ok(ApiResponse<object>.Ok(statistics));
            }
            catch (Exception ex)
            {
                await ErrorTool.ErrorLogAsync(new PortalDbContext(_options), ex, nameof(BookingController));
                return StatusCode(ApiStatusCode.InternalServerError, ApiResponse<object>.Fail(ErrorCodes.SERVER_ERROR, "An error occurred while processing your request."));
            }
        }
        #endregion

        #region POST
        [HttpPost("pending/{id}/transfer")]
        [ValidateSessionToken]
        [ValidateModelRequiredFields]
        public async Task<IActionResult> TransferBookingItem([FromBody] TransferBookingItemQueryParams model, [FromRoute] long id)
        {
            if (model.DestinationGroup is not (TblAssetBookingItem.GROUP_SUPPLY or TblAssetBookingItem.GROUP_PPE or TblAssetBookingItem.GROUP_SE)
                || model.SourceGroup == model.DestinationGroup)
                return BadRequest(ApiResponse<object>.BadRequest("Choose a different destination booking group."));

            await using var context = new PortalDbContext(_options);
            try
            {
                var item = await context.TblAssetBookingItems.AsTracking().SingleOrDefaultAsync(x => x.Id == id && !x.IsDeleted);
                if (item == null)
                    return NotFound(ApiResponse<object>.NotFound("Booking item not found."));

                var source = item.DeliveryRecordItemId.HasValue
                    ? await context.TblDeliveryRecordItems.AsNoTracking().FirstOrDefaultAsync(x => x.Id == item.DeliveryRecordItemId && !x.IsDeleted)
                    : null;
                if (item.Status != TblAssetBookingItem.STATUS_PENDING || model.SourceGroup != item.EffectiveGroup(source?.ItemTypeId))
                    return Conflict(ApiResponse<object>.Conflict("This booking item has changed. Refresh the list and try again."));
                if (model.SourceGroup == TblAssetBookingItem.GROUP_SUPPLY && !(item.Quantity > 0))
                    return BadRequest(ApiResponse<object>.BadRequest("A positive quantity is required to transfer a supply item."));

                item.CodeEncrypted ??= source?.CodeEncrypted;
                item.SpecificationEncrypted ??= source?.ItemSpecificationEncrypted;
                item.VendorId ??= source?.VendorId;
                item.ReorderPoint ??= source?.ReorderPoint;
                item.StorageLocationId ??= source?.StorageLocationId;
                context.TblAssetBookingItems.AddRange(item.TransferTo(model.DestinationGroup));
                await context.SaveChangesAsync();
                await AuditTrailTool.LogActivityAsync(_options, $"Transferred booking item {id} from {model.SourceGroup} to {model.DestinationGroup}", actionBy: model.ActionBySystemUserId);
                return Ok(ApiResponse<object>.Ok("Booking item transferred."));
            }
            catch (DbUpdateConcurrencyException)
            {
                return Conflict(ApiResponse<object>.Conflict("This booking item has changed. Refresh the list and try again."));
            }
            catch (Exception ex)
            {
                await ErrorTool.ErrorLogAsync(new PortalDbContext(_options), ex, nameof(BookingController));
                return StatusCode(ApiStatusCode.InternalServerError, ApiResponse<object>.Fail(ErrorCodes.SERVER_ERROR, "An error occurred while transferring this item."));
            }
        }

        [HttpPost("supply/book")]
        [ValidateSessionToken]
        [ValidateModelRequiredFields]
        public async Task<IActionResult> BookSupplyItem([FromBody] BookSupplyItemQueryParams model)
        {
            await using var context = new PortalDbContext(_options);
            await using var transaction = await context.Database.BeginTransactionAsync();

            try
            {
                TblAssetBookingItem? stagedItem = await _getTools.Booking.GetTblAssetBookingItemAsync(model.BookingItemId, context);

                if (stagedItem == null)
                {
                    await transaction.RollbackAsync();
                    return NotFound(ApiResponse<object>.NotFound("Booking item not found."));
                }

                if (stagedItem.Status != TblAssetBookingItem.STATUS_PENDING)
                {
                    await transaction.RollbackAsync();
                    return StatusCode(ApiStatusCode.Conflict, ApiResponse<object>.Conflict("This item has already been booked or cancelled."));
                }

                string? code = model.Code ?? stagedItem.Code;
                if (await ResolveBookingGroupAsync(stagedItem, context) != TblAssetBookingItem.GROUP_SUPPLY)
                    return Conflict(ApiResponse<object>.Conflict("This item is no longer pending in Supply."));

                long? categoryId = model.CategoryId ?? stagedItem.CategoryId;
                if (stagedItem.TransferGroup != null && (await _getTools.PTA.GetTblPTACategoryAsync(categoryId, context))?.Module != TblAssetBookingItem.GROUP_SUPPLY)
                    categoryId = null;
                string? description = model.Description ?? stagedItem.Description;
                int quantity = model.Quantity ?? stagedItem.Quantity ?? 0;

                // Always insert a new row rather than bumping an existing item's Quantity in place —
                // the stock card and the grouped item list both derive their numbers by treating each
                // TblSupplyItem row as its own dated addition event and summing across rows sharing the
                // same Code/Description. Updating a row in place would hide this booking from the stock
                // card and silently rewrite the original addition's recorded quantity.
                TblSupplyItem newSupplyItem = new()
                {
                    Code = code,
                    IARId = stagedItem.SupplyIARId,
                    CategoryId = categoryId,
                    Description = description,
                    MeasurementUnitId = model.MeasurementUnitId ?? stagedItem.MeasurementUnitId,
                    UnitCost = model.UnitCost ?? stagedItem.UnitCost,
                    ReorderPoint = model.ReorderPoint ?? stagedItem.ReorderPoint,
                    StorageLocationId = model.StorageLocationId ?? stagedItem.StorageLocationId,
                    VendorId = model.VendorId ?? stagedItem.VendorId,
                    Quantity = quantity
                };

                long finalizedSupplyItemId = await _editTools.Supply.EditTblSupplyItemAsync(newSupplyItem, model.ActionBySystemUserId, context);

                int rowsAffected = await _editTools.Booking.MarkBookedAsync(stagedItem, finalizedSupplyItemId, null, model.ActionBySystemUserId, context, TblAssetBookingItem.GROUP_SUPPLY);

                if (rowsAffected == 0)
                {
                    await transaction.RollbackAsync();
                    return StatusCode(ApiStatusCode.Conflict, ApiResponse<object>.Conflict("This item has already been booked or cancelled."));
                }

                await context.SaveChangesAsync();
                await transaction.CommitAsync();

                return Ok(ApiResponse<object>.Ok(new { SupplyItemId = finalizedSupplyItemId }, "Supply item has been booked"));
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                await ErrorTool.ErrorLogAsync(new PortalDbContext(_options), ex, nameof(BookingController));
                return StatusCode(ApiStatusCode.InternalServerError, ApiResponse<object>.Fail(ErrorCodes.SERVER_ERROR, "An error occurred while processing your request."));
            }
        }

        [HttpPost("pta/book")]
        [ValidateSessionToken]
        [ValidateModelRequiredFields]
        public async Task<IActionResult> BookPTAItem([FromBody] BookPTAItemQueryParams model)
        {
            await using var context = new PortalDbContext(_options);
            await using var transaction = await context.Database.BeginTransactionAsync();

            try
            {
                TblAssetBookingItem? stagedItem = await _getTools.Booking.GetTblAssetBookingItemAsync(model.BookingItemId, context);

                if (stagedItem == null)
                {
                    await transaction.RollbackAsync();
                    return NotFound(ApiResponse<object>.NotFound("Booking item not found."));
                }

                if (stagedItem.Status != TblAssetBookingItem.STATUS_PENDING)
                {
                    await transaction.RollbackAsync();
                    return StatusCode(ApiStatusCode.Conflict, ApiResponse<object>.Conflict("This item has already been booked or cancelled."));
                }

                decimal? unitCost = model.UnitCost ?? stagedItem.UnitCost;
                if (model.SourceGroup != null && model.SourceGroup != await ResolveBookingGroupAsync(stagedItem, context))
                    return Conflict(ApiResponse<object>.Conflict("This item's booking group has changed. Refresh the list and try again."));
                string bookingGroup = await ResolveBookingGroupAsync(stagedItem, context, unitCost);
                if (bookingGroup != TblAssetBookingItem.GROUP_PPE && bookingGroup != TblAssetBookingItem.GROUP_SE)
                {
                    await transaction.RollbackAsync();
                    return BadRequest(ApiResponse<object>.BadRequest("This booking item is not a PPE or SE asset."));
                }

                long? unitId = model.MeasurementUnitId ?? stagedItem.MeasurementUnitId;
                TblSupplyUnit? unit = await _getTools.Supply.GetTblSupplyUnitAsync(unitId, context);
                string unitName = unit?.Name ?? string.Empty;

                TblPTA pta = new()
                {
                    Group = bookingGroup,
                    PropertyNumber = model.PropertyNumber ?? stagedItem.SuggestedPropertyNumber,
                    CategoryId = model.CategoryId ?? ((await _getTools.PTA.GetTblPTACategoryAsync(stagedItem.CategoryId, context))?.Module == bookingGroup ? stagedItem.CategoryId : null),
                    LegendId = model.LegendId,
                    Description = model.Description ?? stagedItem.Description,
                    Brand = model.Brand,
                    Model = model.Model,
                    SerialNumber = model.SerialNumber,
                    UnitOfMeasurement = unitName,
                    UnitValue = (double?)unitCost,
                    DateAcquired = stagedItem.DeliveryDate,
                    FiscalDate = stagedItem.DeliveryDate,
                    IsActive = true
                };

                if (bookingGroup == TblPTA.PPE)
                    pta.EstimatedUsefulLife = 0;

                long ptaId = await _editTools.PTA.EditTblPTAAsync(pta, model.ActionBySystemUserId, context, isBatch: false);

                if (model.PlantillaEmployeeId.HasValue || model.NonPlantillaEmployeeId.HasValue)
                {
                    TblPTAMovement movement = new()
                    {
                        PTAId = ptaId,
                        DateAssigned = model.DateAssigned ?? DateTime.UtcNow,
                        PlantillaEmployeeId = model.PlantillaEmployeeId,
                        NonPlantillaEmployeeId = model.NonPlantillaEmployeeId,
                        ActualOfficeId = model.ActualOfficeId,
                        ActualDivisionId = model.ActualDivisionId,
                        IsCurrent = true,
                        IsActive = true
                    };

                    await _editTools.PTA.EditTblPTAMovementAsync(movement, model.ActionBySystemUserId, context, isBatch: false);
                }

                int rowsAffected = await _editTools.Booking.MarkBookedAsync(stagedItem, null, ptaId, model.ActionBySystemUserId, context, bookingGroup, unitCost);

                if (rowsAffected == 0)
                {
                    await transaction.RollbackAsync();
                    return StatusCode(ApiStatusCode.Conflict, ApiResponse<object>.Conflict("This item has already been booked or cancelled."));
                }

                await context.SaveChangesAsync();
                await transaction.CommitAsync();

                return Ok(ApiResponse<object>.Ok(new { PTAId = ptaId }, "Asset has been booked"));
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                await ErrorTool.ErrorLogAsync(new PortalDbContext(_options), ex, nameof(BookingController));
                return StatusCode(ApiStatusCode.InternalServerError, ApiResponse<object>.Fail(ErrorCodes.SERVER_ERROR, "An error occurred while processing your request."));
            }
        }
        #endregion

        #region DELETE
        [HttpDelete("pending/cancel/{id}")]
        [ValidateSessionToken]
        [ValidateModelRequiredFields]
        public async Task<IActionResult> CancelBookingItem([FromQuery] SoloQueryParams model, [FromRoute] long id)
        {
            await using var context = new PortalDbContext(_options);
            await using var transaction = await context.Database.BeginTransactionAsync();

            try
            {
                int rowsAffected = await _editTools.Booking.CancelTblAssetBookingItemAsync(id, model.ActionBySystemUserId, context);

                if (rowsAffected == 0)
                {
                    await transaction.RollbackAsync();
                    return StatusCode(ApiStatusCode.Conflict, ApiResponse<object>.Conflict("This item has already been booked or cancelled."));
                }

                await context.SaveChangesAsync();
                await transaction.CommitAsync();

                return Ok(ApiResponse<object>.Ok("Booking item has been cancelled"));
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                await ErrorTool.ErrorLogAsync(new PortalDbContext(_options), ex, nameof(BookingController));
                return StatusCode(ApiStatusCode.InternalServerError, ApiResponse<object>.Fail(ErrorCodes.SERVER_ERROR, "An error occurred while processing your request."));
            }
        }
        #endregion
    }
}
