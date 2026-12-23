using PortalCommon.Utilities;
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PortalDB.Entities.ASSET.Booking
{
    [Table("tblAssetBookingItems", Schema = "asset")]
    public class TblAssetBookingItem
    {

        #region Constants
        [NotMapped] public const string GROUP_SUPPLY = "Supply";
        [NotMapped] public const string GROUP_PPE = "PPE";
        [NotMapped] public const string GROUP_SE = "SE";

        [NotMapped] public const string STATUS_PENDING = "Pending";
        [NotMapped] public const string STATUS_BOOKED = "Booked";
        [NotMapped] public const string STATUS_CANCELLED = "Cancelled";
        #endregion

        public static string ResolveGroup(long? itemTypeId, string? storedGroup, decimal? unitCost)
        {
            string group = itemTypeId switch
            {
                1 => GROUP_SUPPLY,
                2 => GROUP_PPE,
                3 => GROUP_SE,
                _ => storedGroup ?? string.Empty
            };
            if (unitCost.HasValue && (group == GROUP_PPE || group == GROUP_SE))
                return unitCost.Value >= 50_000m ? GROUP_PPE : GROUP_SE;

            return group;
        }

        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        [Column("AssetBookingItemId")]
        public long Id { get; set; }

        [Column("AssetBookingItemGroup")]
        [MaxLength(20)]
        public string? Group { get; set; }

        [Column("AssetBookingItemTransferGroup")]
        [ConcurrencyCheck, MaxLength(20)]
        public string? TransferGroup { get; set; }

        public string EffectiveGroup(long? sourceItemTypeId, decimal? unitCost = null) =>
            Status == STATUS_PENDING
                ? TransferGroup ?? ResolveGroup(sourceItemTypeId, Group, unitCost ?? UnitCost)
                : Group ?? string.Empty;

        // Supply is staged by quantity. Each property asset needs its own booking and serial number.
        public List<TblAssetBookingItem> TransferTo(string destination)
        {
            TransferGroup = destination;
            if (destination == GROUP_SUPPLY || UnitSequence.HasValue)
                return [];

            int quantity = Quantity ?? 1;
            string? code = Code;
            Quantity = 1;
            UnitSequence = 1;
            if (!string.IsNullOrWhiteSpace(code))
                SuggestedPropertyNumber = $"{code}-001";

            var additionalUnits = new List<TblAssetBookingItem>();
            for (int index = 1; index < quantity; index++)
            {
                var unit = (TblAssetBookingItem)MemberwiseClone();
                unit.Id = 0;
                unit.UnitSequence = index + 1;
                if (!string.IsNullOrWhiteSpace(code))
                    unit.SuggestedPropertyNumber = $"{code}-{index + 1:D3}";
                additionalUnits.Add(unit);
            }
            return additionalUnits;
        }

        [Column("SupplyIARId")]
        public long? SupplyIARId { get; set; }

        [Column("DeliveryRecordId")]
        public long? DeliveryRecordId { get; set; }

        [Column("DeliveryRecordItemId")]
        public long? DeliveryRecordItemId { get; set; }

        [Column("AssetBookingItemUnitSequence")]
        public int? UnitSequence { get; set; }

        [Column("PTACategoryId")]
        public long? CategoryId { get; set; }

        [Column("AssetBookingItemCode")]
        public string? CodeEncrypted { get; set; }
        [NotMapped]
        public string? Code
        {
            get => string.IsNullOrEmpty(CodeEncrypted) ? null : EncryptionHelper.Decrypt(CodeEncrypted);
            set => CodeEncrypted = string.IsNullOrEmpty(value) ? null : EncryptionHelper.Encrypt(value);
        }

        [Column("AssetBookingItemDescription")]
        public string? DescriptionEncrypted { get; set; }
        [NotMapped]
        public string? Description
        {
            get => string.IsNullOrEmpty(DescriptionEncrypted) ? null : EncryptionHelper.Decrypt(DescriptionEncrypted);
            set => DescriptionEncrypted = string.IsNullOrEmpty(value) ? null : EncryptionHelper.Encrypt(value);
        }

        [Column("AssetBookingItemSpecification")]
        public string? SpecificationEncrypted { get; set; }
        [NotMapped]
        public string? Specification
        {
            get => string.IsNullOrEmpty(SpecificationEncrypted) ? null : EncryptionHelper.Decrypt(SpecificationEncrypted);
            set => SpecificationEncrypted = string.IsNullOrEmpty(value) ? null : EncryptionHelper.Encrypt(value);
        }

        [Column("SupplyUnitId")]
        public long? MeasurementUnitId { get; set; }

        [Column("AssetBookingItemQuantity")]
        public int? Quantity { get; set; }

        [Column("AssetBookingItemUnitCost", TypeName = "decimal(18,2)")]
        public decimal? UnitCost { get; set; }

        [Column("AssetBookingItemReorderPoint")]
        public int? ReorderPoint { get; set; }

        [Column("SupplyStorageLocationId")]
        public long? StorageLocationId { get; set; }

        [Column("SupplyVendorId")]
        public long? VendorId { get; set; }

        [Column("AssetBookingItemDeliveryDate")]
        public DateTime? DeliveryDate { get; set; }

        [Column("AssetBookingItemSuggestedPropertyNumber")]
        public string? SuggestedPropertyNumberEncrypted { get; set; }
        [NotMapped]
        public string? SuggestedPropertyNumber
        {
            get => string.IsNullOrEmpty(SuggestedPropertyNumberEncrypted) ? null : EncryptionHelper.Decrypt(SuggestedPropertyNumberEncrypted);
            set => SuggestedPropertyNumberEncrypted = string.IsNullOrEmpty(value) ? null : EncryptionHelper.Encrypt(value);
        }

        [Column("AssetBookingItemStatus")]
        [ConcurrencyCheck]
        [MaxLength(20)]
        public string Status { get; set; } = STATUS_PENDING;

        [Column("AssetBookingItemBookedAt")]
        public DateTime? BookedAt { get; set; }

        [Column("AssetBookingItemBookedBySystemUserId")]
        public long? BookedBySystemUserId { get; set; }

        [Column("FinalizedSupplyItemId")]
        public long? FinalizedSupplyItemId { get; set; }

        [Column("FinalizedPTAId")]
        public long? FinalizedPTAId { get; set; }

        [Column("AssetBookingItemIsActive")]
        public bool IsActive { get; set; } = true;

        [Column("AssetBookingItemIsDeleted")]
        public bool IsDeleted { get; set; } = false;

        [Column("AssetBookingItemCreatedAt")]
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    }
}
