import { useRouter } from 'expo-router';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { View } from 'react-native';
import { textKey, useTextPage, type Scope, type TextItem } from '../api/communityText';
import { ApiError } from '../api/http';
import { formatDate, formatTime } from '../i18n/format';
import { useLang, useLocalizer } from '../i18n/useLang';
import { useSelectedVillage } from '../state/useSelectedVillage';
import { useVillageContext } from '../state/VillageContext';
import { colors, spacing } from '../theme/tokens';
import { AppText } from './AppText';
import { Button } from './Button';
import { Card } from './Card';
import { BodyForm, failureKey, ReportForm, Status, useTextWrite } from './CommunityWrite';
import { Row, Screen } from './Layout';
import { MyNotices } from './MyNotices';
import { EmptyState, PageHeader } from './Sections';

function Entry({ scope, item, parent }: { scope: Scope; item: TextItem; parent?: string }) {
  const { t } = useTranslation();
  const lang = useLang();
  const [panel, setPanel] = useState<'edit' | 'delete' | 'report' | null>(null);
  const [comments, setComments] = useState(false);
  const { submit, busy, error } = useTextWrite(scope);
  // TextItem exposes ownership, not an account id or profile. Do not infer residence or identity.
  const author = t(item.isOwn ? 'participation.you' : 'participation.member');
  return (
    <Card>
      <AppText variant="label" weight="600">
        {t('post.by', { name: author })}
      </AppText>
      <AppText variant="caption" color={colors.textSecondary}>
        {formatDate(item.createdAt, lang)} · {formatTime(item.createdAt, lang)}
        {item.editedAt
          ? ` · ${t('participation.editedAt', { when: `${formatDate(item.editedAt, lang)} ${formatTime(item.editedAt, lang)}` })}`
          : null}
      </AppText>
      <AppText>{item.body || t('participation.withheld')}</AppText>
      {panel === null && (
        <Row>
          {!parent && (
            <>
              <Button
                label={t(
                  item.reacted ? 'participation.unacknowledge' : 'participation.acknowledge',
                  { n: item.reactionCount },
                )}
                variant="secondary"
                selected={item.reacted}
                disabled={busy}
                onPress={() =>
                  void submit({ kind: 'ack', id: item.id, set: !item.reacted }, () => {})
                }
              />
              <Button
                label={t('post.comments', { n: item.commentCount })}
                variant="secondary"
                selected={comments}
                onPress={() => setComments(!comments)}
              />
            </>
          )}
          {item.isOwn && (
            <>
              <Button
                label={t(parent ? 'participation.editReply' : 'participation.edit')}
                disabled={busy}
                variant="secondary"
                onPress={() => setPanel('edit')}
              />
              <Button
                label={t(parent ? 'participation.deleteReply' : 'participation.delete')}
                disabled={busy}
                variant="secondary"
                onPress={() => setPanel('delete')}
              />
            </>
          )}
          {!item.isOwn && (
            <Button
              label={t('participation.report')}
              disabled={busy}
              variant="secondary"
              onPress={() => setPanel('report')}
            />
          )}
        </Row>
      )}
      {busy && <Status message={t('participation.sending')} />}
      {error && <Status message={t(error)} />}
      {panel === 'edit' && (
        <BodyForm scope={scope} edit={item} parent={parent} onClose={() => setPanel(null)} />
      )}
      {panel === 'report' && (
        <ReportForm scope={scope} parent={parent} id={item.id} close={() => setPanel(null)} />
      )}
      {panel === 'delete' && (
        <>
          <AppText>
            {t(parent ? 'participation.deleteComment' : 'participation.deletePost')}
          </AppText>
          <Row>
            <Button
              label={t('participation.confirmDelete')}
              disabled={busy}
              onPress={() =>
                void submit({ kind: 'delete', id: item.id, parent }, () => setPanel(null))
              }
            />
            <Button
              label={t('common.close')}
              variant="secondary"
              disabled={busy}
              onPress={() => setPanel(null)}
            />
          </Row>
        </>
      )}
      {comments && <TextPage scope={scope} parent={item.id} />}
    </Card>
  );
}
function ReadError({ error, retry }: { error: unknown; retry: () => void }) {
  const { t } = useTranslation();
  const router = useRouter();
  return (
    <Card>
      <Status message={t(failureKey(error))} />
      <Row>
        <Button label={t('common.retry')} onPress={retry} />
        {error instanceof ApiError && error.status === 401 && (
          <Button label={t('signIn.title')} onPress={() => router.push('/sign-in')} />
        )}
        {error instanceof ApiError && [403, 404].includes(error.status) && (
          <Button label={t('village.title')} onPress={() => router.push('/village')} />
        )}
      </Row>
    </Card>
  );
}
export function TextPage({
  scope,
  parent,
  compose = false,
}: {
  scope: Scope;
  parent?: string;
  compose?: boolean;
}) {
  const { t } = useTranslation();
  const router = useRouter();
  const [trail, setTrail] = useState<(string | null)[]>([null]);
  const page = useTextPage(scope, parent, trail[trail.length - 1]);
  if (page.isError) return <ReadError error={page.error} retry={() => void page.refetch()} />;
  if (!page.data) return <Status message={t('common.loading')} />;
  if ('denied' in page.data)
    return (
      <ReadError
        error={new ApiError(page.data.denied, { code: 'unavailable' })}
        retry={() => void page.refetch()}
      />
    );
  const { items, page: info } = page.data;
  if (compose)
    return (
      <>
        <AppText>{t('participation.direct')}</AppText>
        <BodyForm scope={scope} />
        <Button
          label={t('participation.view')}
          variant="secondary"
          onPress={() => router.navigate('/community')}
        />
      </>
    );
  return (
    <View style={{ gap: spacing.md }}>
      {!parent && (
        <Button label={t('participation.newPost')} onPress={() => router.navigate('/create')} />
      )}
      {page.isFetching && <Status message={t('common.loading')} />}
      {items.length === 0 && (
        <EmptyState message={t(parent ? 'participation.noComments' : 'participation.noPosts')} />
      )}
      {items.map((item) => (
        <Entry key={item.id} scope={scope} parent={parent} item={item} />
      ))}
      <Row>
        {trail.length > 1 && (
          <Button
            label={t(parent ? 'participation.previousReplies' : 'participation.previous')}
            variant="secondary"
            onPress={() => setTrail(trail.slice(0, -1))}
          />
        )}
        {info.hasMore && (
          <Button
            label={t(parent ? 'participation.nextReplies' : 'participation.next')}
            variant="secondary"
            onPress={() => setTrail([...trail, info.nextCursor])}
          />
        )}
        <Button
          label={t(parent ? 'participation.reloadReplies' : 'participation.reload')}
          variant="secondary"
          disabled={page.isFetching}
          onPress={() => void page.refetch()}
        />
      </Row>
      {parent && <BodyForm scope={scope} parent={parent} />}
    </View>
  );
}
function CreateChoice({ scope }: { scope: Scope }) {
  const { t } = useTranslation();
  const [kind, setKind] = useState<'post' | 'announcement'>('post');
  return (
    <>
      <Row>
        {(['post', 'announcement'] as const).map((k) => (
          <Button
            key={k}
            selected={kind === k}
            variant={kind === k ? 'primary' : 'secondary'}
            label={t(`notice.${k}`)}
            onPress={() => setKind(k)}
          />
        ))}
      </Row>
      <AppText>{t('notice.review')}</AppText>
      {kind === 'post' ? <TextPage scope={scope} compose /> : <MyNotices scope={scope} />}
    </>
  );
}
export function CommunityParticipation({ compose = false }: { compose?: boolean }) {
  const { t } = useTranslation();
  const router = useRouter();
  const ctx = useVillageContext();
  const village = useSelectedVillage();
  const localize = useLocalizer();
  const s =
    ctx.actor && ctx.signedInAt && ctx.villageId && !ctx.browseOnly
      ? { actor: ctx.actor, signedInAt: ctx.signedInAt, villageId: ctx.villageId }
      : null;
  return (
    <Screen>
      <PageHeader title={t(compose ? 'create.title' : 'community.title')} />
      {village && (
        <AppText weight="600">
          {t('create.postingTo', { village: localize(village.name).text })}
        </AppText>
      )}
      {ctx.error ? (
        <ReadError error={new ApiError(0, { code: 'network_error' })} retry={ctx.retry} />
      ) : ctx.loading ? (
        <Status message={t('common.loading')} />
      ) : s ? (
        compose ? (
          <CreateChoice key={JSON.stringify(textKey(s))} scope={s} />
        ) : (
          <TextPage key={JSON.stringify(textKey(s))} scope={s} />
        )
      ) : (
        <Card>
          <Status message={t(ctx.actor ? 'participation.choose' : 'participation.signIn')} />
          <Button
            label={t(ctx.actor ? 'village.title' : 'signIn.title')}
            onPress={() => router.push(ctx.actor ? '/village' : '/sign-in')}
          />
        </Card>
      )}
    </Screen>
  );
}
