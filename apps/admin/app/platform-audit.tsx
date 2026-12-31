import { AuditPanel } from './audit';
import type { PlatformPanelProps } from './community-lifecycle';

export function PlatformAudit({ actor, lang, blocked, checkSession }: PlatformPanelProps) {
  return <AuditPanel actor={actor} lang={lang} blocked={blocked} lostScope={checkSession} />;
}
