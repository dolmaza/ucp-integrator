/** The operation editor's sections, in reading order; each is a ruled section of the operation's sheet. */
export const operationSections = ['request', 'mapping', 'errors', 'test'] as const
export type OperationSection = (typeof operationSections)[number]
export const sectionId = (section: OperationSection) => `operation-${section}`
