/** Local-only directory confirmation messages. No paths are sent to the server. */
export function approvalMessages(locale: string) {
  return locale.toLowerCase().startsWith("zh") ? {
    prompt: (count: number, path: string) =>
      `已手动指定 ${count} 次。以后将此目录的所有回合固定到 ${path}？跨项目目录请取消。`,
    saved: (file: string) => `已保存目录关联。删除以下文件可解除关联：${file}`,
    failed: "未能保存目录关联",
  } : {
    prompt: (count: number, path: string) =>
      `Assigned manually ${count} times. Pin all future turns here to ${path}? Cancel for shared directories.`,
    saved: (file: string) => `Directory pinned. Remove this file to unpin: ${file}`,
    failed: "Could not save directory binding",
  };
}
