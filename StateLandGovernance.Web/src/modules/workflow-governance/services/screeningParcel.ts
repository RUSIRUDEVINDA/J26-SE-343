/**
 * The officer can name the C1 parcel for a case in the URL (?parcelId=) or in the screening panel.
 * Only a well-formed GUID is accepted; anything else is ignored so a bad link never reaches the API.
 */
const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const EMPTY_GUID = "00000000-0000-0000-0000-000000000000";

export function parseParcelId(value: string | null | undefined): string | undefined {
  const text = value?.trim();
  if (!text || !GUID.test(text)) return undefined;
  const normalised = text.toLowerCase();
  return normalised === EMPTY_GUID ? undefined : normalised;
}
