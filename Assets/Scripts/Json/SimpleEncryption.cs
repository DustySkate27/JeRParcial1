using System;
using System.Text;

/// <summary>
/// Encriptación XOR (como en la presentación) con clave de varios caracteres.
/// El mismo método de XOR encripta y desencripta. El resultado se guarda en Base64
/// para que sea texto seguro de escribir en un archivo.
/// </summary>
public static class SimpleEncryption
{
    // CAMBIÁ ESTA CLAVE por una propia y no la compartas
    private const string SecretKey = "Cambiame_Por_Tu_Clave_2026!";

    public static string Encrypt(string plainText)
    {
        byte[] data = Encoding.UTF8.GetBytes(plainText);
        ApplyXor(data);
        return Convert.ToBase64String(data);
    }

    public static bool TryDecrypt(string cipherText, out string plainText)
    {
        try
        {
            byte[] data = Convert.FromBase64String(cipherText.Trim());
            ApplyXor(data);
            plainText = Encoding.UTF8.GetString(data);
            return true;
        }
        catch (Exception)
        {
            plainText = null;
            return false;
        }
    }

    // Recorre los bytes y los combina con la clave (que se repite cíclicamente)
    private static void ApplyXor(byte[] data)
    {
        byte[] key = Encoding.UTF8.GetBytes(SecretKey);

        for (int i = 0; i < data.Length; i++)
        {
            data[i] = (byte)(data[i] ^ key[i % key.Length]);
        }
    }
}