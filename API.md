# 小西会议 3.0 接口说明

正式环境统一使用 HTTPS，路径前缀 /api/v1/。除特别说明，均为 POST、JSON 对象请求、JSON 响应。所有 POST 必带 X-XiaoXi: 3。桌面请求用 Authorization: Bearer 加会话令牌，网页使用 HttpOnly Cookie。失败返回非 2xx HTTP 状态及 error 字段。401 重新登录，403 权限不足，409 版本冲突或唯一性约束，429 暂缓重试。不要把模型密钥放在 URL、日志、桌面配置中。

| 操作 | 入参和用途 |
|---|---|
| login | login、password、可选 web 布尔值。返回 user、policy、templates，桌面另有 token |
| me / logout | 空对象。读取会话和企业策略 / 注销当前会话 |
| password | old、password。首次改密前其他业务受限 |
| save | 完整会议快照。返回 rev、archived、audio。单条会议的修改用不同 mutation，重试须重用原 mutation 和 rev |
| list | 可选 q、who、from、to、state、dept、group、category、mode、page。日期 YYYY-MM-DD 含截止日。state 为 ready、pending、empty，mode 为 local、cloud。返回 total 和 rows，每页 15 条 |
| detail | id。按本人、内部分享或普通会议原文权限获取详情 |
| share | id、shared。创建者设置英文逗号分隔的员工账号，空串取消。保密会议禁止 |
| upload?id=编号 | POST 原始 PCM WAV，长度必须等于 bytes+44，企业策略须允许归档 |
| audio/编号 | GET 网页 Cookie 鉴权，支持 Range 回听 |
| asr | POST 原始单声道 PCM WAV，16 kHz 16 bit，每片最多 300 秒，返回 text。账号需获云端权限 |
| minutes / analysis | id、rev。返回生成记录 id，使用 job 查询。保密会议禁止。纪要回写增加 rev |
| jobs / job | 空对象取最近 50 条，或传 id 取指定生成。状态 queued、running、done、failed，字段 result 和 err |
| stats / report | 可选 from、to、dept。stats 返回部门统计，report 返回异步生成编号，仅分析员和管理员可生成企业报告 |
| users / user | 获取用户列表或提交 id、login、name、dept、groups、role、active、reader、cloud、password。无 id 创建。有 id 更新，密码留空不变。role 为 member、manager、admin |
| deleteUser / revoke | 指定 id。逻辑删除账号或强退，历史记录保留 |
| config / policy | 获取脱敏配置或更新 audio（text / optional / all）、offline、auto、ai。策略按全量提交 |
| model / probe | kind（minutes / analysis / asr）、url、model、key。同地址空密钥沿用已保存值。探测不保存 |
| template | name、prompt。同名覆盖 |
| audit | 最近 300 条审计记录 |

### 会议提交示例

```json
{
  "id":"c0e8d31271f1496bb7b6d67d4cf3236c",
  "mutation":"b530c4ddfa424828a5046a7df52a3826",
  "rev":0,
  "title":"产品说明会",
  "started":"2026-12-25 09:00:00",
  "people":"讲解员、参会人",
  "notes":"重点说明版本差异",
  "transcript":"[00:00:00] 今天介绍本次更新。",
  "summary":"",
  "bytes":320000,
  "mode":"local",
  "category":"通用会议",
  "private":false,
  "manual":false
}
```

id 和 mutation 使用 32 位小写十六进制 UUID。started 使用客户端当地时间。bytes 为标准化 WAV 音频数据字节数，不含 44 字节文件头。首次 rev 为 0，随后带上次返回版本。manual 表示紧接着手动发起纪要，避免自动重复提交。重复提交同一版本会去重，过期版本请取 detail 对照处理。不同人员独立录制同一场会议会产生多份记录，统计按记录计数。数据库字段与索引请见 server/schema.sql，部署包中对应 runtime/schema.sql。

