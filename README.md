# 小西会议 · 企业版

Windows 录音与本地语音识别、企业会议网页、集中式 AI 纪要和会议效率分析。服务端使用 Kubernetes 和 PostgreSQL。默认仅同步会议文字和元数据。

**[下载 V3.0 安装包与部署包](../../releases/tag/v3.0.0)**　·　[接口说明](API.md)　·　[测试记录](TESTS.md)

> 请先部署服务端并建立员工账号。Windows 版首次登录需要联网。建议使用 Release 中的 XiaoXi-3.0-Source.zip 获取含模型的完整离线源码。通过 Git 克隆后，请安装 Git LFS 并执行 git lfs pull 取回 client/assets 中的模型。GitHub 自动生成的源代码快照可能只包含模型指针。
>
> 下文的部署指令在 Release 中的 XiaoXi-3.0-K8s.zip 解压目录下执行。若从仓库构建镜像，请使用 server 子目录作为 Docker 构建上下文，将镜像推入私有仓库后调用 deploy.ps1，省略 -BuildPush。

## 试部署手册

这是面向公司内部使用的 Windows 客户端、Web 用户中心、管理后台、API 和后台模型服务。提供可构建的服务端及 Kubernetes 部署文件。未连接贵公司生产环境，未发布镜像或修改域名。建议先试点验收。

**先部署服务端，后安装员工客户端。** 新客户端登录依赖企业服务，首次登录必须联网。如果 2.2 正在使用，请在测试电脑上试装，待域名和账号就绪后再推广。

## 1. 交付物与边界

- Windows x64 安装程序内含本地 X-ASR，支持 Windows 10/11 x64、.NET Framework 4.8 和 Windows 媒体功能。安装至当前用户，安装包未签名。使用同一程序目录升级 2.2，旧版会议不自动上传。
- 部署包包含已发布的跨平台 .NET 10 程序 runtime、运行镜像 Dockerfile、Helm Chart、站点参数示例、部署脚本、备份恢复脚本、测试说明和手册。可用现有镜像构建流水线构建，无须安装服务端 SDK。包内无生产账号、证书、真实模型密钥或 OCI 镜像。
- 完整源码包另含 client、server、tests。server/Dockerfile 支持从源代码构建。Vue 3 静态网页由 .NET 托管，无需外部 CDN。模型生成使用独立 Worker，PostgreSQL 保存队列和业务数据，不额外依赖 Redis。客户端用加密的本机记录保存同步状态，使用短轮询取回结果。未实现待办、催办、验收、员工任务完成率或绩效排名。
- 本版云端转写兼容 multipart 文件接口。录音期间显示本地实时预览，结束后每 5 分钟一段送云端识别。保密模式禁用外部模型，文字仍同步至公司服务器。建议使用耳机避免混音时扬声器回声。没有说话人身份识别或专用回声消除。
- 本版优先满足 V3.0 主流程。离线缓存限当前设备，跨设备历史在网页版查看。会议详情支持文本导出和浏览器打印为 PDF。未包含 Word 导出、批量账号导入、复杂部门树、自动升级、知识库、预算管控、厂商专用流式 ASR 或定时周报。分组和部门使用员工资料中的标签，角色权限独立设置。

## 2. 试点环境

准备 Linux 节点的 Kubernetes 集群、kubectl、Helm 3、可推送和拉取的私有镜像仓库、持久卷、Ingress 控制器和证书。部署脚本需 PowerShell 7.2+，也可手工使用 Helm。集群与发布机都要能拉取所需基础镜像，内网环境先同步到公司仓库。

默认部署 1 个 API、1 个 Worker、1 个单实例 PostgreSQL 16，数据库盘 30 Gi、录音盘 50 Gi。默认仅同步文字和元数据。按每小时 115.2 MB 的 PCM 录音估算，开启全量录音归档前应扩容并设置用量告警。建议节点合计预留 4 核和 8 至 16 GB 内存作为试点起点。200 人是规划规模，尚未进行该并发量的压测。单实例数据库及单 API 会有维护停机窗口。有可用性要求的场景建议外接受管 PostgreSQL 并启用备份和容灾。

## 3. 从部署包发布

解压部署包，在其根目录打开 PowerShell。下列参数换成实际值。默认发布名为 xiaoxi，首次建库脚本依赖这一名称。

```powershell
$ctx = '替换为目标集群上下文'
$image = 'registry.company.internal/meeting/xiaoxi:3.0.0'
kubectl config get-contexts
kubectl --context $ctx create namespace xiaoxi
kubectl --context $ctx -n xiaoxi create secret tls xiaoxi-tls --cert=fullchain.pem --key=privkey.pem
Copy-Item site.example.yaml site.yaml
```

若命名空间或 TLS Secret 已准备好，跳过对应创建命令。证书需要覆盖 huiyi.xiya3333.com。证书私钥、环境凭据及自定义配置请放在受控位置，不提交源码。私有仓库需在该命名空间预建拉取 Secret 并设置 imagePullSecret。

编辑 site.yaml。将 modelHosts 设置为用英文逗号分隔的真实模型主机名，例如 `"relay.company.internal,speech.company.internal"`，不含协议、端口和路径。空值会禁用模型访问。只列入可信的接收方。同时在集群侧限制服务出网范围，避免向元数据地址和非授权内网服务发请求。配置数据库、录音卷的 storageClass 或使用集群默认值。Ingress 默认使用 nginx 类和对应注解，使用其他控制器时调整上传大小、强制 HTTPS 和超时规则。检查反向代理不会缓存私密内容。

```powershell
./deploy.ps1 -Context $ctx -Image $image -Values site.yaml -RenderOnly
./deploy.ps1 -Context $ctx -Image $image -Values site.yaml -BuildPush -Initialize
```

- RenderOnly 仅执行 Helm 检查与模板渲染。BuildPush 使用本地 Docker 构建并推送镜像。已有 CI 发布镜像时去掉 BuildPush。Initialize 仅用于**内置数据库首次部署**，会提示设置 admin 初始密码，并随机生成数据库密码及模型密钥加密主密钥。已存在 Secret 时脚本拒绝覆盖。部署失败后排查重试时去掉 Initialize。
- 生产使用不可变版本标签或镜像摘要。更新时更换 Image，保留已有 Secret 和卷。密钥通过环境变量加载，更新 Secret 后重启 API 和 Worker。XX_KEY 必须单独安全备份，直接替换会导致已有模型密钥无法解密。
- 也可手动运行 `helm upgrade --install xiaoxi ./helm -n xiaoxi -f site.yaml --set-string image=$image --kube-context $ctx --wait --timeout 10m`。先由密钥平台创建下节的 Secret。
- 发布后将 huiyi.xiya3333.com 解析到实际 Ingress 入口。检查 TLS 证书和 DNS，确认 Internet 暴露范围符合公司的访问控制要求。初期可使用内网 DNS 或 VPN。

### 使用外部 PostgreSQL

设置 database.bundled 为 false，跳过 Initialize。请先在命名空间自行创建名为 xiaoxi-secrets 的 Opaque Secret，或在 values 中修改 secretName。无需在 values 写任何明文密钥。

| 键 | 内容 |
|---|---|
| XX_DB | Npgsql 连接串，例如 Host=数据库主机;Database=xiaoxi;Username=应用用户;Password=密码;SSL Mode=VerifyFull;Maximum Pool Size=25 |
| XX_KEY | 对 32 字节随机数据做 Base64 编码，仅用于加密模型凭据，API 与所有 Worker 共用 |
| XX_ADMIN | 空库首次启动创建 admin 的初始密码，10 至 128 字符，首次登录必须修改 |
| POSTGRES_PASSWORD | 仅内置 PostgreSQL 需要，需与 XX_DB 一致 |

使用独立数据库，应用用户应拥有该库内建表、索引及读写权限。按数据库连接上限设置每个 Pod 连接池。API 横向扩展需支持 ReadWriteMany 的共享卷，同时设置 audio.accessMode 和 apiReplicas。增加 workerReplicas 可并行生成，请结合模型限额。系统启动时会用数据库事务锁初始化表结构。后台任务入库，执行进程中断后约 10 分钟释放租约，极端故障下外部模型可能重复计费。

## 4. 发布检查与初始化

```powershell
kubectl --context $ctx -n xiaoxi get deployment,statefulset,pods,pvc,ingress
kubectl --context $ctx -n xiaoxi logs deployment/xiaoxi-api --tail=80
kubectl --context $ctx -n xiaoxi logs deployment/xiaoxi-worker --tail=80
Invoke-RestMethod https://huiyi.xiya3333.com/health
Invoke-RestMethod https://huiyi.xiya3333.com/ready
```

health 检查应用进程，ready 检查数据库。首次启动数据库可能需要等待。PVC 长时间 Pending 时检查 StorageClass 和容量，镜像拉取失败时检查仓库凭据。代理返回 413 时检查上传体积限制。外接 TLS 数据库应配置受信任证书。

打开 https://huiyi.xiya3333.com/admin，账号 admin。用部署时设置的初始密码登录并立即修改。登录令牌最长 7 天，修改密码会撤销其他会话。网页凭 Cookie 访问，桌面会话由当前 Windows 账户保护。用户删除为逻辑删除，历史归属保留，原账号名不重复使用。

1. **组织与用户**。填写账号、姓名、部门和多个逗号分隔的分组。员工只能看本人和共享会议。分析员和管理员能看公司汇总。全公司普通会议的原文和归档录音权限、云端转写权限单独勾选。保密会议仅创建者可见，授权管理员也不例外。运维管理员可管理授权，需要限制任职人员并检查审计记录。
2. **模型与策略**。分别配置纪要、分析、ASR。可填写 HTTPS 服务根地址、带版本前缀的基础路径或完整的兼容端点。文本使用 Bearer 认证和 /chat/completions，返回 choices[0].message.content。语音使用 /audio/transcriptions，上传 model 与 file，返回 text。只填根域名会自动加 /v1。分析模型未填时沿用纪要模型。点击测试发送试验文字或一秒静音，可能产生费用，部分 ASR 拒绝静音需用已授权音频复测。换地址须重新填写 Key，密钥不会下发到桌面端。
3. **企业策略**。默认允许短时离线、仅同步文字、手动生成。可选允许员工归档录音或强制归档、自动生成纪要、自动分析普通会议。外部模型会接收业务文字或音频，请先获得相应授权。录音归档和云端识别是独立选项。保密会议仍受企业录音归档策略约束。策略主要影响新同步的内容，关闭归档不删除历史录音。
4. **效率分析**。选择日期和部门，先查询，再生成报告。汇总按当前发起人部门计算会议数、累计及平均时长、超一小时场次和已有纪要数。所有场次进入汇总，内容样本仅来自当前用户有权查阅且已做单场分析的最近 100 场普通会议。如需全公司内容分析，先授权指定管理人读取全公司普通会议，并启用自动分析或对历史会议逐场点击分析。缺少样本时仅对统计进行分析。结果供复核，不作员工绩效评分。
5. **生成记录**。查看本人最近 50 次生成进度和报告。外部服务失败请先确认允许列表、API Key、模型名、模型上下文、额度及响应格式。登录失效请重新登录。会话禁用在下次服务端请求生效，已离线设备须等联网或离线许可到期。
6. **审计**。查看最近 300 条操作，包括登录、会议详情、共享、播放、账号管理和模型配置等。日志不是完整的合规审计系统，导出到本机后的文件仍需企业自行管理。

## 5. 员工使用

安装后启动小西会议，账号首次登录需设置新密码。默认地址为 https://huiyi.xiya3333.com。如需内网试点，可在安装目录放置仅含 HTTPS 站点地址的 server.txt，确保文件只有可信人员可改。切换站点后重新登录。旧版 profile.dat 不会被读取或迁移。

在「系统设置」选择麦克风、系统声音或混合，选择本地或授权云端模式、纪要模板及是否保密。进入「会议录音」填写主题、参会人，确认已告知参会人后开始。可暂停、继续、记笔记和插入时间点。结束后等待最后一段识别完成。无需点击生成纪要即可同步。使用「会议记录 → 导入录音」可导入 WAV、AAC、MP3 或 M4A，单段最长 12 小时，先在本机保存 WAV 副本。

会议详情页可编辑文字和随手记，点击「生成纪要」会先同步最新内容。生成期间关掉等待不会撤回已提交的模型请求。网页查看全账号历史，支持按标题或正文、时间、用户、组、部门、方式和状态筛选。归档后可播放录音，点击带时间戳的原文定位。可共享给指定员工账号。客户端删除仅删除本机文件。

默认启用保持登录时，临时断网可在最近一次成功在线认证的 24 小时内打开客户端继续本地录音。联网且客户端运行空闲时约每 30 秒检查一次，也可以点击「立即同步」。不同账号本地库分开，元数据用 DPAPI 保护，本地 WAV 是普通文件，建议公司启用磁盘保护。版本冲突时请先导出本地稿，再在「处理冲突」中选择采用服务端新版。本地旧稿以加密 .backup 文件保留。旧版迁移在系统设置中多选原来的 .sj 文件，确认归属后才上传，源文件保留。

## 6. 运维、备份与回退

- 在维护窗口暂停写入和新生成请求，等待在途任务完成。先由密钥平台备份 Secret，尤其是 XX_KEY。对内置库，Linux 管理机运行 `bash backup.sh 集群上下文 xiaoxi`，将数据库转储、录音归档与清单转存到权限受控的加密备份存储。外部数据库按平台快照流程执行。脚本依赖 kubectl、容器内 pg_dump、pg_restore 和 tar。备份包包含会话信息和敏感资料，不得外发。
- 恢复演练使用隔离集群或独立的 -restore 结尾命名空间，禁止外网访问，关闭 Ingress 和模型调用，按原 Secret 和独立空卷安装同名发布。执行 `bash restore.sh 恢复集群上下文 xiaoxi-restore 备份目录`。脚本停止演练环境应用，恢复空卷与独立新库 xiaoxi_restore。修改恢复命名空间 XX_DB 指向新库，先保持 workerReplicas 为 0，撤销恢复库的旧会话并检查待处理生成请求。验证账号、会议数量、录音、模型解密后再规划切换。脚本未在真实集群执行，先在隔离环境验证。
- 版本回退使用 helm history 和 helm rollback，先确认数据库结构兼容。卸载 Helm 发布前备份，保留的 PVC 和密钥不要随意删除。按公司要求制订数据保留、备份轮换、域名证书续期、监控和密钥轮换流程。
- 上线前完成镜像及依赖审核、Windows 代码签名、Ingress 限流、日志及对象访问审查、持久卷加密和恢复演练。试点完成后再评估扩容。

## 7. 开发与验证

客户端在 Windows x64 运行 `./client/build.ps1 -Test -Package`。真实音频测试可传 `-Formats -Sample 已授权的中英语音.wav`，格式检查用上游 X-ASR 0.wav 的样本内容作断言。服务端在 server 目录执行 `dotnet restore --locked-mode` 和 `dotnet publish -c Release -o ../runtime -p:UseAppHost=false`。Vue 运行库已随包包含。详见 TESTS.md 和 API.md。

