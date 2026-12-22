import { useState, useEffect, useImperativeHandle, forwardRef } from 'react';
import { Card, CardContent, CardHeader, CardTitle } from '../ui/card';
import { Input } from '../ui/input';
import { Button } from '../ui/button';
import { ArrowLeftRight, Loader2, Search, PackageCheck, Ban } from 'lucide-react';
import { isAxiosError } from 'axios';
import { toast } from 'sonner';
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '../ui/table';
import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from '../ui/alert-dialog';
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '../ui/dialog';
import { getPendingBookingItems, cancelBookingItem, transferBookingItem } from '@/api/booking/bookingApi';
import { BookingGroup, PendingBookingItem } from '@/types/booking';
import { formatCurrency } from '@/utils/formatters';
import { BookSupplyItemModal } from './BookSupplyItemModal';
import { BookPTAItemModal } from './BookPTAItemModal';

interface PendingItemsListProps {
  group: BookingGroup;
  onBooked: () => void;
}

export interface PendingItemsListRef {
  reload: () => Promise<void>;
}

export const PendingItemsList = forwardRef<PendingItemsListRef, PendingItemsListProps>(
  function PendingItemsListComponent({ group, onBooked }, ref) {
    const [items, setItems] = useState<PendingBookingItem[]>([]);
    const [loading, setLoading] = useState(false);
    const [searchInput, setSearchInput] = useState('');

    const [bookingItem, setBookingItem] = useState<PendingBookingItem | null>(null);
    const [cancellingItem, setCancellingItem] = useState<PendingBookingItem | null>(null);
    const [cancelling, setCancelling] = useState(false);
    const [transferItem, setTransferItem] = useState<PendingBookingItem | null>(null);
    const [transferringTo, setTransferringTo] = useState<BookingGroup | null>(null);

    const loadItems = async (search?: string) => {
      try {
        setLoading(true);
        const result = await getPendingBookingItems(group, 'Pending', 1, 9999, search ?? searchInput);
        setItems(result.items);
      } catch (error) {
        const message = error instanceof Error ? error.message : 'Failed to load pending items';
        toast.error(message);
        setItems([]);
      } finally {
        setLoading(false);
      }
    };

    useImperativeHandle(ref, () => ({ reload: () => loadItems() }));

    useEffect(() => {
      loadItems();
      // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [group]);

    const handleSearch = () => loadItems(searchInput);

    const handleBookSuccess = () => {
      setBookingItem(null);
      loadItems();
      onBooked();
    };

    const handleTransfer = async (destination: BookingGroup) => {
      if (!transferItem || transferringTo) return;
      setTransferringTo(destination);
      try {
        await transferBookingItem(transferItem.id, group, destination);
        setTransferItem(null);
        toast.success(`Transferred to ${destination}`);
        onBooked();
      } catch (error) {
        const message = isAxiosError(error) ? error.response?.data?.message : undefined;
        toast.error(message || (error instanceof Error ? error.message : 'Failed to transfer booking item'));
        if (isAxiosError(error) && [404, 409].includes(error.response?.status ?? 0)) {
          setTransferItem(null);
          onBooked();
        }
      } finally {
        setTransferringTo(null);
      }
    };

    const confirmCancel = async () => {
      if (!cancellingItem) return;
      try {
        setCancelling(true);
        await cancelBookingItem(cancellingItem.id);
        toast.success('Booking item cancelled');
        setCancellingItem(null);
        loadItems();
        onBooked();
      } catch (error) {
        const message = error instanceof Error ? error.message : 'Failed to cancel booking item';
        toast.error(message);
      } finally {
        setCancelling(false);
      }
    };

    return (
      <div className="space-y-4">
        <Card>
          <CardContent className="pt-6">
            <div className="flex gap-2">
              <Input
                placeholder="Search by code or description..."
                value={searchInput}
                onChange={(e) => setSearchInput(e.target.value)}
                onKeyDown={(e) => e.key === 'Enter' && handleSearch()}
              />
              <Button onClick={handleSearch} disabled={loading}>
                {loading ? <Loader2 className="w-4 h-4 mr-2 animate-spin" /> : <Search className="w-4 h-4 mr-2" />}
                Search
              </Button>
              <Button
                variant="outline"
                onClick={() => {
                  setSearchInput('');
                  loadItems('');
                }}
              >
                Clear
              </Button>
            </div>
          </CardContent>
        </Card>

        <Card>
          <CardHeader>
            <CardTitle>
              Pending {group} Items
              <span className="text-sm font-normal text-muted-foreground ml-2">({items.length} total)</span>
            </CardTitle>
          </CardHeader>
          <CardContent>
            {loading ? (
              <div className="flex justify-center items-center py-8">
                <Loader2 className="w-6 h-6 animate-spin text-blue-600" />
              </div>
            ) : items.length === 0 ? (
              <div className="text-center py-8 text-muted-foreground">
                No items pending booking for {group}
              </div>
            ) : (
              <div className="overflow-x-auto">
                <Table className="text-sm">
                  <TableHeader>
                    <TableRow>
                      <TableHead>Code</TableHead>
                      <TableHead>Description</TableHead>
                      <TableHead>Category</TableHead>
                      {group !== 'Supply' && <TableHead>Suggested Property No.</TableHead>}
                      <TableHead>Qty</TableHead>
                      <TableHead>Unit Cost</TableHead>
                      <TableHead>Source IAR</TableHead>
                      <TableHead>Actions</TableHead>
                    </TableRow>
                  </TableHeader>
                  <TableBody>
                    {items.map((item) => (
                      <TableRow key={item.id}>
                        <TableCell className="font-mono">{item.code || 'N/A'}</TableCell>
                        <TableCell>{item.description || 'N/A'}</TableCell>
                        <TableCell>{item.category?.name || 'N/A'}</TableCell>
                        {group !== 'Supply' && (
                          <TableCell className="font-mono">{item.suggestedPropertyNumber || 'N/A'}</TableCell>
                        )}
                        <TableCell>{item.quantity ?? 'N/A'}</TableCell>
                        <TableCell>{item.unitCost != null ? formatCurrency(item.unitCost) : 'N/A'}</TableCell>
                        <TableCell>{item.iarNumber || 'N/A'}</TableCell>
                        <TableCell>
                          <div className="flex gap-1">
                            <Button variant="ghost" size="sm" onClick={() => setBookingItem(item)}>
                              <PackageCheck className="w-4 h-4 mr-1" />
                              Book
                            </Button>
                            <Button variant="ghost" size="sm" onClick={() => setTransferItem(item)}>
                              <ArrowLeftRight className="w-4 h-4 mr-1" />
                              Transfer
                            </Button>
                            <Button
                              variant="ghost"
                              size="sm"
                              className="text-red-600 hover:text-red-700"
                              onClick={() => setCancellingItem(item)}
                            >
                              <Ban className="w-4 h-4 mr-1" />
                              Cancel
                            </Button>
                          </div>
                        </TableCell>
                      </TableRow>
                    ))}
                  </TableBody>
                </Table>
              </div>
            )}
          </CardContent>
        </Card>

        {group === 'Supply' ? (
          <BookSupplyItemModal
            item={bookingItem && bookingItem.group === 'Supply' ? bookingItem : null}
            onClose={() => setBookingItem(null)}
            onSuccess={handleBookSuccess}
          />
        ) : (
          <BookPTAItemModal
            item={bookingItem && bookingItem.group !== 'Supply' ? bookingItem : null}
            onClose={() => setBookingItem(null)}
            onSuccess={handleBookSuccess}
          />
        )}

        <Dialog open={!!transferItem} onOpenChange={(open) => !open && !transferringTo && setTransferItem(null)}>
          <DialogContent>
            <DialogHeader>
              <DialogTitle>Transfer pending item</DialogTitle>
              <DialogDescription>
                Choose where to move <strong>{transferItem?.description || transferItem?.code}</strong> from {group}.
                {group === 'Supply' && (transferItem?.quantity ?? 0) > 1 &&
                  ` All ${transferItem?.quantity} units will move. Each unit will be booked separately.`}
              </DialogDescription>
            </DialogHeader>
            <DialogFooter>
              {(['Supply', 'PPE', 'SE'] as const).filter(destination => destination !== group).map(destination => (
                <Button key={destination} variant="outline" disabled={!!transferringTo} onClick={() => handleTransfer(destination)}>
                  {transferringTo === destination && <Loader2 className="w-4 h-4 mr-2 animate-spin" />}
                  Move to {destination}
                </Button>
              ))}
            </DialogFooter>
          </DialogContent>
        </Dialog>

        <AlertDialog open={!!cancellingItem} onOpenChange={(open) => !open && setCancellingItem(null)}>
          <AlertDialogContent>
            <AlertDialogHeader>
              <AlertDialogTitle>Cancel Booking Item</AlertDialogTitle>
              <AlertDialogDescription>
                Are you sure you want to cancel booking for{' '}
                <span className="font-semibold">{cancellingItem?.description || cancellingItem?.code}</span>?
                This item will no longer be available to book.
              </AlertDialogDescription>
            </AlertDialogHeader>
            <AlertDialogFooter>
              <AlertDialogCancel disabled={cancelling}>Back</AlertDialogCancel>
              <AlertDialogAction onClick={confirmCancel} disabled={cancelling} className="bg-red-600 hover:bg-red-700">
                {cancelling ? <Loader2 className="w-4 h-4 mr-2 animate-spin" /> : null}
                Cancel Item
              </AlertDialogAction>
            </AlertDialogFooter>
          </AlertDialogContent>
        </AlertDialog>
      </div>
    );
  }
);
