export function parsePlateNumber(value: string): { prefix: string; serial: string } | null {
  const match = value.trim().toUpperCase().match(/^(\d{2}[A-Z])\s*(?:-\s*)?(\d{3})\.?([0-9]{2})$/);
  return match ? { prefix: match[1], serial: match[2] + match[3] } : null;
}

export function formatPlateNumber(value: string): string {
  const plate = parsePlateNumber(value);
  return plate ? `${plate.prefix} - ${plate.serial}` : value.trim().toUpperCase();
}

export function matchesAuctionSearch(plateNumber: string, provinceCode: string, description: string, query: string): boolean {
  const text = query.trim().toLowerCase();
  if (!text) return true;
  const compact = (value: string) => value.toLowerCase().replace(/[\s.-]/g, '');
  const plateQuery = compact(text);
  return Boolean(plateQuery && compact(plateNumber).includes(plateQuery))
    || `${provinceCode} ${description}`.toLowerCase().includes(text);
}
