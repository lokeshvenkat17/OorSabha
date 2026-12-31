import { useRef, useState, type ComponentRef } from 'react';
import { useTranslation } from 'react-i18next';
import { TextInput } from 'react-native';
import { type NoticeFields, type NoticeWrite, type Submission } from '../api/announcements';
import { createIntent, validBody } from '../api/communityText';
import { isLang, LANGUAGES } from '../i18n/languages';
import { useLang } from '../i18n/useLang';
import { colors, fontSizes, radii, spacing } from '../theme/tokens';
import { AppText } from './AppText';
import { Button } from './Button';
import { Card } from './Card';
import { Status } from './CommunityWrite';
import { Row } from './Layout';

const offset = 330 * 60_000;
function localMinute(iso: string | null | undefined) {
  return iso ? new Date(Date.parse(iso) + offset).toISOString().slice(0, 16).replace('T', ' ') : '';
}
// One explicit time zone across devices. Round-trip to reject calendar overflow (e.g. February 30).
export function windowInstant(input: string, original?: string | null) {
  if (!input.trim()) return null;
  if (original && localMinute(original) === input) return original;
  if (!/^\d{4}-\d{2}-\d{2} \d{2}:\d{2}$/.test(input)) return undefined;
  const time = Date.parse(input.replace(' ', 'T') + ':00+05:30');
  if (!Number.isFinite(time)) return undefined;
  const iso = new Date(time).toISOString();
  return localMinute(iso) === input ? iso : undefined;
}
export type Send = (command: NoticeWrite, done?: () => void) => Promise<void>;
export function NoticeEditor({
  item,
  busy,
  send,
  close,
}: {
  item?: Submission;
  busy: boolean;
  send: Send;
  close: () => void;
}) {
  const { t } = useTranslation(),
    lang = useLang();
  const [title, setTitle] = useState(item?.fields.title ?? ''),
    [body, setBody] = useState(item?.fields.body ?? '');
  const [language, setLanguage] = useState(
    isLang(item?.fields.language) ? item.fields.language : lang,
  );
  const [start, setStart] = useState(localMinute(item?.fields.effectiveAt)),
    [end, setEnd] = useState(localMinute(item?.fields.expiresAt));
  const [error, setError] = useState<'participation.invalid' | 'notice.invalidWindow' | null>(null);
  const intent = useRef(createIntent()),
    inputs = useRef<(ComponentRef<typeof TextInput> | null)[]>([]);
  function save() {
    const effectiveAt = windowInstant(start, item?.fields.effectiveAt),
      expiresAt = windowInstant(end, item?.fields.expiresAt);
    const bad = !validBody(title, 160)
      ? 0
      : !validBody(body, 2000)
        ? 1
        : effectiveAt === undefined
          ? 2
          : expiresAt === undefined ||
              (expiresAt !== null &&
                (Date.parse(expiresAt) <= Date.now() ||
                  (effectiveAt && Date.parse(expiresAt) <= Date.parse(effectiveAt))))
            ? 3
            : -1;
    if (bad >= 0 || effectiveAt === undefined || expiresAt === undefined) {
      setError(bad < 2 ? 'participation.invalid' : 'notice.invalidWindow');
      inputs.current[bad]?.focus();
      return;
    }
    const fields: NoticeFields = {
      language,
      title: title.trim(),
      body: body.trim(),
      effectiveAt,
      expiresAt,
    };
    void send(
      item
        ? { kind: 'edit', id: item.id, input: { expectedVersion: item.version, fields } }
        : { kind: 'create', input: { requestId: intent.current(JSON.stringify(fields)), fields } },
      close,
    );
  }
  const fields = [
    { label: t('notice.title'), value: title, set: setTitle, max: 160 },
    { label: t('notice.body'), value: body, set: setBody, max: 2000 },
    { label: t('notice.start'), value: start, set: setStart, max: 16 },
    { label: t('notice.end'), value: end, set: setEnd, max: 16 },
  ];
  return (
    <Card>
      <AppText variant="heading">{t(item ? 'notice.edit' : 'notice.new')}</AppText>
      <AppText>{t('participation.privacy')}</AppText>
      <AppText>{t('notice.language')}</AppText>
      <Row>
        {LANGUAGES.map((l) => (
          <Button
            key={l}
            label={t(`languages.${l}`)}
            variant={l === language ? 'primary' : 'secondary'}
            selected={l === language}
            disabled={busy}
            onPress={() => setLanguage(l)}
          />
        ))}
      </Row>
      {fields.map((f, i) => (
        <Field
          key={i}
          label={f.label}
          value={f.value}
          set={(v) => {
            f.set(v);
            setError(null);
          }}
          max={f.max}
          multiline={i === 1}
          busy={busy}
          inputRef={(node) => {
            inputs.current[i] = node;
          }}
        />
      ))}
      {error && <Status message={t(error)} />}
      <Row>
        <Button label={t('notice.save')} disabled={busy} onPress={save} />
        <Button variant="secondary" label={t('common.close')} disabled={busy} onPress={close} />
      </Row>
    </Card>
  );
}
function Field({
  label,
  value,
  set,
  max,
  multiline,
  busy,
  inputRef,
}: {
  label: string;
  value: string;
  set: (v: string) => void;
  max: number;
  multiline: boolean;
  busy: boolean;
  inputRef: (n: ComponentRef<typeof TextInput> | null) => void;
}) {
  return (
    <>
      <AppText>{label}</AppText>
      <TextInput
        ref={inputRef}
        accessibilityLabel={label}
        value={value}
        onChangeText={set}
        maxLength={max}
        editable={!busy}
        multiline={multiline}
        style={{
          minHeight: multiline ? 90 : 48,
          borderWidth: 1,
          borderColor: colors.border,
          borderRadius: radii.md,
          padding: spacing.md,
          color: colors.textPrimary,
          fontSize: fontSizes.body,
        }}
      />
    </>
  );
}
