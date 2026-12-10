namespace RemoteSupport.Client;

/// <summary>
/// Проверка прав администратора на подключение. В реальном развёртывании
/// здесь используется System.DirectoryServices.AccountManagement:
///
///   using var ctx = new PrincipalContext(ContextType.Domain);
///   using var group = GroupPrincipal.FindByIdentity(ctx, allowedGroupName);
///   return group?.Members.Any(m => m.SamAccountName == adminLogin) == true;
///
/// плюс проверку, что соединение реально пришло по Kerberos/NTLM-токену
/// (например, через подписанный AuthRequest), а не просто строку с логином —
/// иначе это не аутентификация, а просто надпись. Здесь — заглушка с комментарием,
/// чтобы проект компилировался без реального домена под рукой.
/// </summary>
internal static class DomainAuthorizer
{
    public static bool IsMemberOfAllowedGroup(string adminLogin, string allowedGroup)
    {
        // TODO: заменить на реальную проверку через AccountManagement + подпись токена Kerberos.
        // Временная проверка на этапе разработки: разрешаем всё, но ЛОГИРУЕМ явно,
        // чтобы это не осталось незамеченным при переходе в прод.
        System.Diagnostics.Debug.WriteLine(
            $"[DEV STUB] DomainAuthorizer.IsMemberOfAllowedGroup({adminLogin}, {allowedGroup}) -> true (заглушка, требует реализации для прод)");
        return true;
    }
}
