# tools/ 下均为本机开发与验证用命令行脚本：以下规则面向可复用模块/对外 cmdlet，不适用于这类脚本。
@{
    ExcludeRules = @(
        'PSAvoidUsingWriteHost'                       # 命令行脚本的控制台进度输出
        'PSUseBOMForUnicodeEncodedFile'               # 统一用 pwsh 7 运行，UTF-8 无 BOM
        'PSUseApprovedVerbs'                          # 脚本内私有辅助函数
        'PSUseSingularNouns'
        'PSUseShouldProcessForStateChangingFunctions'
        'PSAvoidUsingPlainTextForPassword'            # 仅本机 robot 开发口令 / 环境变量名
        'PSReviewUnusedParameter'                     # 误报：脚本级参数在嵌套函数/脚本块中使用
        'PSAvoidUsingBrokenHashAlgorithms'            # SHA1 用于比对上游包注册表公布的 shasum，非安全用途
        'PSAvoidDefaultValueSwitchParameter'          # build_crosszone_player.ps1 -NoGraphics 默认开启是既有调用约定
    )
}
