# 代码签名说明

## 当前状态

LongShot 1.4.18 的发布文件目前是**未签名**版本，因为环境中没有可用的代码签名证书和私钥。不能用自签名证书冒充可信发布者。

检查方式：

```powershell
Get-AuthenticodeSignature .\LongShot.exe | Format-List Status,StatusMessage,SignerCertificate
```

当前预期 `Status` 为 `NotSigned`。Windows SmartScreen 可能显示“未知发布者”，这不代表程序包含网络或上传行为。

## 签名步骤

需要由证书颁发机构签发的代码签名证书。推荐使用支持硬件令牌或云 HSM 的 OV/EV 证书。

```bat
signtool sign /fd SHA256 /tr http://timestamp.digicert.com /td SHA256 /a LongShot.exe
signtool verify /pa /v LongShot.exe
```

签名后再计算 SHA-256：

```bat
certutil -hashfile LongShot.exe SHA256
```

## 发布前检查

1. 在干净的 Release 构建上签名，签名后不要再次修改文件。
2. 验证时间戳，确保证书过期后签名仍可验证。
3. 同时发布 SHA-256，并通过独立渠道发布校验值。
4. 妥善保管私钥；不要把 `.pfx`、密码或 HSM 凭据放入仓库或发布包。
5. 若更换证书，在更新记录中说明签名主体变化。

## 自动更新

当前版本不包含自动更新。若未来加入自动更新，应默认关闭或明确告知用户，并只接受通过独立签名验证的更新包；不应仅依赖 HTTPS 或哈希值。
