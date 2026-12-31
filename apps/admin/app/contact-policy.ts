import type { components } from '@villora/api-client';
import { contactCopy } from './contact-copy';
export type StaffContact = components['schemas']['StaffContact'];
export type Draft = components['schemas']['ContactDraft'];
export const basis = 'institution-published-office-landline';
export const ticketPattern = /^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$/;
export const categories = Object.keys(
  contactCopy.en.categories,
) as (keyof typeof contactCopy.en.categories)[];
export function officialSource(raw: string) {
  if (raw.length > 256 || !/^https:\/\/[A-Za-z0-9./_-]+$/.test(raw)) return false;
  try {
    return /\.(gov|nic)\.in$/.test(new URL(raw).hostname);
  } catch {
    return false;
  }
}
export function istInput(iso?: string) {
  if (!iso) return '';
  const time = Date.parse(iso);
  return Number.isFinite(time) ? new Date(time + 330 * 60_000).toISOString().slice(0, 19) : '';
}
/** Leave an unchanged cutoff exact (including sub-second precision); send edited IST input as UTC. */
export function cutoffInstant(value: string, original?: string) {
  if (original && value === istInput(original)) return original;
  const time = Date.parse(value + '+05:30');
  return Number.isFinite(time) ? new Date(time).toISOString() : '';
}
export function validDraft(d: Draft, now: Date) {
  const limit = new Date(now);
  limit.setUTCFullYear(now.getUTCFullYear() + 1);
  return (
    d.institution.length >= 2 &&
    d.institution.length <= 120 &&
    d.institution === d.institution.trim() &&
    /\p{L}/u.test(d.institution) &&
    /^[\p{L}\p{Mn}\p{Mc} .-]+$/u.test(d.institution) &&
    /^\+91-8577-2[0-9]{5}$/.test(d.officeLandline) &&
    officialSource(d.sourceUrl) &&
    categories.some((c) => c === d.category) &&
    d.publicationBasis === basis &&
    ticketPattern.test(d.reason) &&
    [d.nextReviewAt, d.expiresAt].every((s) => Date.parse(s) > +now && Date.parse(s) <= +limit)
  );
}
