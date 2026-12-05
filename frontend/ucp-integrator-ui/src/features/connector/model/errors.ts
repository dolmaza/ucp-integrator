import { isApiError } from '@/shared/api/httpClient'

const known = [
  'Connector.AlreadyExists',
  'Connector.NameRequired',
  'Connector.DraftAlreadyOpen',
  'Connector.NotADraft',
  'Connector.NotTested',
  'Connector.NeverPublished',
  'Connector.AlreadyActive',
  'Connector.StaleRevision',
  'Connector.DefinitionChangedDuringTest',
  'Connector.DefinitionHasProblems',
  'Connector.OperationNotDefined',
  'Connector.TemplateNotFound',
  'Connector.VersionNotFound',
] as const

/** The i18n key that explains a failed connector action, from the API's error code. */
export function actionErrorKey(error: unknown): string {
  if (isApiError(error, 0)) return 'connector.errors.network'
  if (isApiError(error, 403)) return 'connector.errors.forbidden'
  if (isApiError(error) && error.code && (known as readonly string[]).includes(error.code)) {
    return `connector.errors.${error.code.replace('Connector.', '')}`
  }
  return 'connector.errors.unexpected'
}
