import { useQueryClient } from '@tanstack/react-query';
import { useEffect, useRef, useState, type ComponentRef } from 'react';
import { useTranslation } from 'react-i18next';
import { StyleSheet, TextInput } from 'react-native';
import { meKey } from '../api/account';
import {
  categories,
  createIntent,
  hasContact,
  textKey,
  validBody,
  writeText,
  type Category,
  type Command,
  type Scope,
} from '../api/communityText';
import { ApiError } from '../api/http';
import { colors, fontSizes, radii, spacing } from '../theme/tokens';
import { AppText } from './AppText';
import { Button } from './Button';
import { Card } from './Card';
import { Row } from './Layout';

export function failureKey(error: unknown) {
  if (error instanceof ApiError) {
    if (error.status === 0) return 'participation.connection' as const;
    if (error.status === 401) return 'participation.signIn' as const;
    if (error.status === 403 || error.status === 404) return 'participation.denied' as const;
    if (error.status === 429) return 'participation.limited' as const;
    if (error.problem.code === 'already_reported') return 'participation.alreadyReported' as const;
    if (error.status === 400) return 'participation.invalid' as const;
  }
  return 'participation.failed' as const;
}
export function Status({ message }: { message: string }) {
  return (
    <AppText accessibilityRole="alert" accessibilityLiveRegion="polite">
      {message}
    </AppText>
  );
}
// Writes stay in the mounted form, never in a persisted/offline queue. Abort the old scope's
// pending preflight/request on unmount and ignore late completions.
export function useTextWrite(s: Scope) {
  const client = useQueryClient();
  const active = useRef<AbortController | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<ReturnType<typeof failureKey> | null>(null);
  useEffect(() => () => active.current?.abort(), []);
  async function submit(command: Command, done: () => void) {
    if (active.current) return;
    const controller = new AbortController();
    active.current = controller;
    setError(null);
    setBusy(true);
    try {
      await writeText(s, command, controller.signal);
      if (controller.signal.aborted) return;
      // Invalidate only this account/session/village; reports never appear on the feed.
      if (command.kind !== 'report') await client.invalidateQueries({ queryKey: textKey(s) });
      if (!controller.signal.aborted) done();
    } catch (err) {
      if (!controller.signal.aborted) {
        setError(err instanceof TypeError ? 'participation.connection' : failureKey(err));
        if (err instanceof ApiError && [401, 403, 404].includes(err.status)) {
          void client.invalidateQueries({ queryKey: textKey(s) });
          if (err.status === 401) void client.invalidateQueries({ queryKey: meKey });
        }
      }
    } finally {
      active.current = null;
      if (!controller.signal.aborted) setBusy(false);
    }
  }
  return { submit, busy, error };
}
export function BodyForm({
  scope,
  parent,
  edit,
  onClose,
}: {
  scope: Scope;
  parent?: string;
  edit?: { id: string; body: string };
  onClose?: () => void;
}) {
  const { t } = useTranslation();
  const [body, setBody] = useState(edit?.body ?? '');
  const [published, setPublished] = useState(false);
  const [invalid, setInvalid] = useState(false);
  const intent = useRef(createIntent());
  const field = useRef<ComponentRef<typeof TextInput>>(null);
  const { busy, error, submit } = useTextWrite(scope);
  const max = parent ? 1000 : 2000;
  const label = t(
    parent
      ? edit
        ? 'participation.editReplyBody'
        : 'participation.commentBody'
      : edit
        ? 'participation.editBody'
        : 'participation.postBody',
  );
  const send = () => {
    setPublished(false);
    if (!validBody(body, max)) {
      setInvalid(true);
      field.current?.focus();
      return;
    }
    const text = body.trim();
    void submit(
      edit
        ? { kind: 'edit', parent, id: edit.id, input: { body: text } }
        : { kind: 'create', parent, input: { body: text, requestId: intent.current(text) } },
      () => {
        setBody('');
        intent.current = createIntent();
        setPublished(true);
        onClose?.();
      },
    );
  };
  return (
    <Card>
      <AppText variant="heading">{label}</AppText>
      <AppText>{t('participation.privacy')}</AppText>
      <TextInput
        ref={field}
        accessibilityLabel={label}
        editable={!busy}
        multiline
        maxLength={max}
        style={styles.input}
        value={body}
        onChangeText={(v) => {
          setBody(v);
          setInvalid(false);
          setPublished(false);
        }}
      />
      {invalid && (
        <Status message={t(hasContact(body) ? 'participation.privacy' : 'participation.invalid')} />
      )}
      {error && <Status message={t(error)} />}
      {busy && <Status message={t('participation.sending')} />}
      {published && <Status message={t('participation.published')} />}
      <Row>
        <Button
          label={t(
            edit
              ? 'participation.save'
              : parent
                ? 'participation.addComment'
                : 'participation.publish',
          )}
          onPress={send}
          disabled={busy}
        />
        {onClose && (
          <Button label={t('common.close')} variant="secondary" onPress={onClose} disabled={busy} />
        )}
      </Row>
    </Card>
  );
}
export function ReportForm({
  scope,
  parent,
  id,
  close,
}: {
  scope: Scope;
  parent?: string;
  id: string;
  close: () => void;
}) {
  const { t } = useTranslation();
  const [category, setCategory] = useState<Category>('spam');
  const intent = useRef(createIntent());
  const { submit, busy, error } = useTextWrite(scope);
  const [sent, setSent] = useState(false);
  return (
    <Card>
      <AppText variant="heading">{t('participation.report')}</AppText>
      {sent ? (
        <Status message={t('participation.reported')} />
      ) : (
        <>
          <AppText>{t('participation.reportReason')}</AppText>
          <Row>
            {categories.map((c) => (
              <Button
                key={c}
                variant={c === category ? 'primary' : 'secondary'}
                selected={c === category}
                label={t(`participation.${c}`)}
                disabled={busy}
                onPress={() => setCategory(c)}
              />
            ))}
          </Row>
          {error && <Status message={t(error)} />}
          {busy && <Status message={t('participation.sending')} />}
          <Button
            label={t('participation.sendReport')}
            disabled={busy}
            onPress={() =>
              void submit(
                {
                  kind: 'report',
                  parent,
                  id,
                  input: { category, requestId: intent.current(category) },
                },
                () => setSent(true),
              )
            }
          />
        </>
      )}
      <Button label={t('common.close')} disabled={busy} variant="secondary" onPress={close} />
    </Card>
  );
}
const styles = StyleSheet.create({
  input: {
    minHeight: 100,
    textAlignVertical: 'top',
    borderColor: colors.border,
    borderWidth: 1,
    borderRadius: radii.md,
    padding: spacing.md,
    color: colors.textPrimary,
    backgroundColor: colors.background,
    fontSize: fontSizes.body,
  },
});
