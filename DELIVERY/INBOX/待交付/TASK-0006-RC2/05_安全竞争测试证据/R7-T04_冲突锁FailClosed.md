# R7-T04：无法取得禁止删除共享的目录句柄（Fail-Closed）

- **测试方法**：`Task0006SecurityEnumerationTests.R7_T04_ConflictingDeleteShareLock_FailsClosedWithoutDowngrade`
- **设计**：预先以 `DELETE | FILE_LIST_DIRECTORY` 打开 `Reports` 目录，使随后省略 `FILE_SHARE_DELETE` 的安全锁定打开必然触发 `STATUS_SHARING_VIOLATION`。
- **实测结果**（来自 `security-enumeration-tests.log`）：
  - `RebuildStatus=SecurityRejected`, `Note=Cannot safely open/create directory 'Reports' (NTSTATUS=0xC0000043).`
  - `LoadHistoryAsync` 返回 `Status=SecurityRejected`, `SecurityRejected=True`, `Entries=[]`，绝不降级共享模式或伪装为空历史。
